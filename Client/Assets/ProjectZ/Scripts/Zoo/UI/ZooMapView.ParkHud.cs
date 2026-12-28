using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform parkTools, hudMenu, penTools;
        Text storedCount, inboxCount, hudTitle;
        readonly Text[] hudRows = new Text[3];
        readonly RawImage[] favourites = new RawImage[3];
        bool showTasks = true, showReceipts = true;
        int hudMode;

        static void IconTile(Text label, int width, int height, int iconSize, bool caption)
        {
            var box = (RectTransform)label.transform.parent;
            box.sizeDelta = new Vector2(width,height);
            var plate = box.GetComponent<ZooPlate>();
            plate.radius = caption ? 23 : height*.5f;
            var icon = box.GetComponentInChildren<ZooGlyph>(true).rectTransform;
            icon.anchoredPosition = new Vector2(0,caption ? 11 : 0);
            icon.sizeDelta = Vector2.one*iconSize;
            var text = label.rectTransform;
            text.anchorMin = text.anchorMax = Mid;
            text.anchoredPosition = new Vector2(0,-height*.5f+18);
            text.sizeDelta = new Vector2(width-6,25);
            label.alignment = TextAnchor.MiddleCenter;
            label.resizeTextMaxSize = 17;
            label.fontSize = 17;
            label.enabled = caption;
        }

        Text HudBadge(Text target, int x,int y)
        {
            var badge = Panel(target.transform.parent,"Count",Mid,x,y,32,29,new Color32(193,63,42,255),14,true);
            return Copy(badge,"",0,1,30,23,16,Color.white,TextAnchor.MiddleCenter);
        }

        static void SetBadge(Text target, int count)
        {
            Show(target,count>0);
            if(count>0) target.text=count>99 ? "99+" : count.ToString();
        }

        void CreateParkHud()
        {
            // Keep the original Button instances and listeners. Modal and edit
            // modes can still switch off the whole bottom dock at once.
            shopButton.transform.parent.SetParent(dock,false);
            dock.sizeDelta = new Vector2(390,88);
            int i=0;
            foreach (var label in new[]{leftNav,centreNav,rightNav,shopButton})
            {
                IconTile(label,88,83,37,true);
                Anchor(label,Mid,new Vector2(-147+98*i++,0));
            }
            storageButton=ButtonAt(lifeUI,"Storage",Word("보관함","Storage"),ZooIcon.Storage,0,0,136,49,Ink,Cream,OpenStorage,18);
            storedCount=HudBadge(storageButton,61,20);
            parkTools=At(lifeUI,"Park shortcuts",TR,-205,-52,370,62);
            Text Shortcut(string id, ZooIcon icon, int x, int mode)
            {
                var b=ButtonAt(parkTools,id,"",icon,x,0,62,62,Ink,mode==2?Honey:Cream,()=>ShowParkMenu(mode));
                IconTile(b,62,62,32,false);
                return b;
            }
            Shortcut("Star residents",ZooIcon.Star,0,2);
            inboxCount=HudBadge(Shortcut("Park inbox",ZooIcon.Mail,74,1),24,21);
            Shortcut("View settings",ZooIcon.Options,148,3);
            shelterFeesButton = ButtonAt(parkTools, "Shelter fees", "", ZooIcon.Coin, 74, -70,
                210, 49, Cream, Forest, OpenShelterBill, 18);
            Show(shelterFeesButton, false);
            void MapButton(Text label,int x)
            {
                IconTile(label,62,62,32,false);
                label.transform.parent.SetParent(parkTools,false);
                Anchor(label,Mid,new Vector2(x,0));
            }
            MapButton(harborButton,-148);
            MapButton(overview,-74);
            Show(toggle,false);
            IconTile(transport,110,96,48,true);
            StyleEditControl();

            hudMenu=Panel(lifeUI,"Park menu",TR,-187,-236,330,264,Cream,26);
            hudTitle=Copy(hudMenu,"",-18,94,236,37,23,Ink);
            var close=ButtonAt(hudMenu,"Dismiss","",ZooIcon.Cross,128,94,44,44,Mist,Forest,HideParkMenu);
            IconTile(close,44,44,19,false);
            for(int row=0;row<3;row++)
            {
                hudRows[row]=ButtonAt(hudMenu,"Action "+row,"",ZooIcon.Info,0,35-62*row,292,54,Mist,Ink,()=>{},18);
                favourites[row]=Picture(hudRows[row].transform.parent,-118,0,46);
                favourites[row].raycastTarget=false;
            }
            HideParkMenu();
            penTools=Panel(lifeUI,"Habitat shortcuts",Mid,0,0,222,69,Ink,28);
            void Quick(ZooIcon icon,int x,UnityAction click)
            {
                var b=ButtonAt(penTools,icon.ToString(),"",icon,x,0,58,54,Cream,Forest,click);
                IconTile(b,58,54,29,false);
            }
            Quick(ZooIcon.Move,-70,()=>{
                var root=activePen.Region.transform;
                ToggleEditing();
                if(editing) SelectObject(root);
            });
            Quick(ZooIcon.Star,0,OpenSets);
            Quick(ZooIcon.Focus,70,()=>{
                var best=herd.Data.animals.Where(a=>a.habitatId==PenId).OrderByDescending(a=>ZooPopularity.Score(herd.Data,a)).FirstOrDefault();
                if(best!=null) SelectAnimal(best);
                else Primary();
            });
            penTools.gameObject.SetActive(false);
        }

        void StyleEditControl()
        {
            if (!editing)
            {
                IconTile(editButton,88,83,36,true);
                editButton.text=Word("편집","Edit");
                Anchor(editButton,BR,new Vector2(-190,66));
                return;
            }
            var rect=(RectTransform)editButton.transform.parent;
            rect.sizeDelta=new Vector2(158,54);
            var icon=rect.GetComponentInChildren<ZooGlyph>(true).rectTransform;
            icon.anchoredPosition=new Vector2(-52,0);
            icon.sizeDelta=Vector2.one*26;
            editButton.rectTransform.anchoredPosition=Vector2.right*14;
            editButton.rectTransform.sizeDelta=new Vector2(110,46);
        }

        void FitParkHud(float w)
        {
            var storage=(RectTransform)storageButton.transform.parent;
            storage.localScale=wallet.localScale;
            float rowY=-52-70*storage.localScale.x;
            Anchor(storageButton,TL,new Vector2(20+444*storage.localScale.x,rowY));
            float scale=Mathf.Min(1f,(w-36)/1000f);
            parkTools.localScale=Vector3.one*scale;
            parkTools.anchoredPosition=new Vector2(-20-185*scale,-52);
            // Reserve space on both sides, including for the renovation timer on the third row.
            float start=storage.anchoredPosition.x+(storage.sizeDelta.x*.5f+24)*storage.localScale.x;
            // Fit between the two top groups on wide displays. On narrower
            // screens, keep the full clock beside Storage on the second row.
            float clockLeft = 20 + (AccountSpan + 14) * storage.localScale.x;
            float clockRight = w - 20 - 384 * scale;
            bool top = clockRight - clockLeft >= clockPanel.sizeDelta.x * storage.localScale.x;
            clockPanel.localScale = storage.localScale;
            clockPanel.anchoredPosition = top ? new Vector2((clockLeft + clockRight) * .5f, -52) :
                new Vector2(start + clockPanel.sizeDelta.x * .5f * storage.localScale.x, rowY);
            if (!top) start += (clockPanel.sizeDelta.x + 12) * storage.localScale.x;
            float end=w-20-(shelterFeesButton.transform.parent.gameObject.activeSelf ? 234*scale : 0);
            note.localScale=wallet.localScale;
            float width=note.sizeDelta.x*note.localScale.x;
            note.anchoredPosition=page == Page.Animal ? new Vector2(20 + (width-w)*.5f,rowY) : start+width<=end
                ? new Vector2(Mathf.Clamp(0,start+(width-w)*.5f,end-(width+w)*.5f),rowY)
                : new Vector2((w-width)*.5f-20,rowY-70*note.localScale.y);
            dock.localScale=Vector3.one*Mathf.Clamp((w-298)/390f,.66f,1);
            dock.anchoredPosition=new Vector2(20+195*dock.localScale.x,66);
            Anchor(transport,BR,new Vector2(-76,72));
            Anchor(shelter,BR,new Vector2(-103,165));
            tip.localScale=Vector3.one*Mathf.Clamp((w-710f)/444f,.68f,.88f);
            tip.anchoredPosition=w<1080 ? new Vector2(-32,184) : new Vector2(77,66);
        }

        void UpdateParkHud(bool free)
        {
            Show(storageButton,free);
            Show(toggle,false);
            parkTools.gameObject.SetActive(free);
            if (free) RefreshShelterShortcut();
            if (!free) HideParkMenu();
            if(!editing)
            {
                Anchor(editButton,BR,new Vector2(-190,66));
                editButton.text=Word("편집","Edit");
            }
            if(!showTasks) tip.gameObject.SetActive(false);
            if(free) SetBadge(inboxCount,herd.Data.animals.Count(a=>a.pending||a.Sheltered));
            penTools.gameObject.SetActive(page==Page.Pen && !GuidingCare && !editing && offer==null && !narrow);
        }

        void PlaceParkActions(Rect area,float scale)
        {
            if (!penTools || !penTools.gameObject.activeSelf || activePen==null) return;
            var at=(Vector2)view.WorldToScreenPoint(activePen.Region.transform.TransformPoint(activePen.Centre));
            at.y-=Mathf.Min(205,area.height/scale*.27f)*scale;
            at.y=Mathf.Clamp(at.y,area.yMin+165*scale,area.yMax-124*scale);
            at.x=Mathf.Clamp(at.x,area.xMin+132*scale,area.xMax-535*scale);
            SetMapPin(penTools,at);
        }

        void HideParkMenu()
        {
            hudMode=0;
            hudMenu.gameObject.SetActive(false);
        }

        void ShowParkMenu(int mode)
        {
            if(hudMode==mode){HideParkMenu();return;}
            hudMode=mode;
            hudMenu.gameObject.SetActive(true);
            hudMenu.SetAsLastSibling();
            for(int i=0;i<hudRows.Length;i++)
            {
                Show(hudRows[i],false);
                favourites[i].gameObject.SetActive(false);
                ZooPortraits.ShowSex(hudRows[i], null);
                hudRows[i].transform.parent.GetComponentInChildren<ZooGlyph>(true).enabled=true;
            }
            void Row(int index,string title,ZooIcon icon,UnityAction action)
            {
                var b=hudRows[index];
                Show(b,true);
                Change(b,title,icon,Mist,Ink);
                var button=b.transform.parent.GetComponent<Button>();
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(()=>{HideParkMenu();action();});
            }
            if(mode==1)
            {
                hudTitle.text=Word("동물원 소식","Park inbox");
                int waiting=herd.Data.animals.Count(a=>a.pending), sheltered=herd.Data.animals.Count(a=>a.Sheltered);
                Row(0,waiting>0?Word($"귀환한 동물  {waiting}마리",$"Arrivals  {waiting}"):Word("동물 도감","Animal records"),
                    ZooIcon.Paw,()=>{if(waiting>0) BrowseArrivals(false);else OpenRecords();});
                if (waiting > 0) Row(1,Word("동물 도감","Animal guide"), ZooIcon.Paw, OpenRecords);
                else Row(1,Word($"보관 중인 상품  {PendingOrders}개",$"In storage  {PendingOrders}"),ZooIcon.Storage,OpenStorage);
                Row(2,sheltered>0?Word($"보호 중인 동물  {sheltered}마리",$"Sheltered  {sheltered}"):Word("운영 현황","Park finances"),
                    ZooIcon.Chart,()=>{if(sheltered>0) OpenShelter();else Visit(Page.Income);});
            }
            else if(mode==2)
            {
                hudTitle.text=Word("인기 동물","Visitor favourites");
                int n=0;
                foreach(var a in herd.Data.animals.Where(a=>a.Exhibited).OrderByDescending(a=>ZooPopularity.Score(herd.Data,a)).ThenByDescending(guests.Photos).Take(3))
                {
                    int rank=++n;
                    var name=string.IsNullOrWhiteSpace(a.name)?SpeciesName(a.prefabKey):NameOf(a);
                    string id=a.id.Substring(0,4).ToUpperInvariant();
                    int score = ZooPopularity.Score(herd.Data,a);
                    Row(rank-1,Word($"{name} #{id}   {rank}위 · {score}점",$"{name} #{id}   #{rank} · {score} pts"),ZooIcon.Heart,()=>SelectAnimal(a));
                    hudRows[rank-1].resizeTextMinSize = 12;
                    ZooPortraits.ShowSex(hudRows[rank-1], a.Female);
                    hudRows[rank-1].transform.parent.GetComponentInChildren<ZooGlyph>(true).enabled=false;
                    favourites[rank-1].gameObject.SetActive(true);
                    DrawPortrait(favourites[rank-1],a);
                }
                if(n==0) Row(0,Word("사육장에 동물 배치하기","Choose a habitat"),ZooIcon.Leaf,()=>Visit(Page.Regions));
                if(n<3) Row(2,Word("관람 세트 효과","Viewing bonuses"),ZooIcon.Star,OpenSets);
            }
            else
            {
                hudTitle.text=Word("화면 설정","View settings");
                string State(bool active)=>active?Word("켜짐","On"):Word("꺼짐","Off");
                Row(0,Word("시설 이름    ","Names    ")+State(showFacilities),ZooIcon.Tag,()=>showFacilities=!showFacilities);
                Row(1,Word("돌봄 안내    ","Care tips    ")+State(showTasks),ZooIcon.Paw,()=>{showTasks=!showTasks;UpdateLifeUI();});
                Row(2,Word("수익 알림    ","Sales    ")+State(showReceipts),ZooIcon.Coin,()=>showReceipts=!showReceipts);
            }
        }
    }
}
