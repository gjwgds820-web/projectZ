using UnityEngine;
using UnityEngine.UI;
using System.Linq;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform workPanel, workFill;
        Text workRush, workClock, workHint, officeWork;
        bool workFromMarket;
        ZooWorkKind siteType;
        Transform siteRoot;
        GameObject siteModel;
        Material sitePaint;
        Mesh siteMesh;
        Texture2D sitePalette;

        string WorkTime(ZooWorkKind kind) => ZooWork.Minutes(kind) + Word("분", " min");
        bool FirstBuildPaused => herd.Data.work.tutorial && !herd.Data.parkOpened;

        string WorkName(ZooWork job) => job.kind switch
        {
            ZooWorkKind.Habitat => RegionName(herd.Pen(job.target).Region) + Word(" 사육장", " habitat"),
            ZooWorkKind.Office => Word("직원 사무실", "Staff office"),
            ZooWorkKind.Shelter => Word("보호소 건설", "Shelter"),
            ZooWorkKind.Kiosk => Word("편의시설 설치", "Service"),
            ZooWorkKind.KioskUpgrade => Word("편의시설 강화", "Service upgrade"),
            ZooWorkKind.PortUpgrade => Word("항구 확장", "Port upgrade"),
            ZooWorkKind.OfficeExpansion => Word("휴게실 확장", "Office expansion"),
            ZooWorkKind.Incubator => Word("부화기 설치", "Incubator"),
            ZooWorkKind.IncubatorUpgrade => Word("부화기 강화", "Incubator upgrade"),
            _ => Word("사육장 강화", "Habitat upgrade")
        };

        void WorkStarted()
        {
            purchaseTime = Time.unscaledTime;
            SyncSite();
            UpdateLifeUI();
            ShowConstruction();
        }

        void ShowConstruction()
        {
            if (!herd.Data.HasWork || workPanel || Shopping || switchingScene) return;
            var root = InOffice ? officeCanvas.transform : canvas.transform;
            tracking = false;
            workPanel = Panel(root, "Construction shade", Mid, 0, 0, 0, 0, new Color(.03f,.11f,.09f,.36f),0,true);
            workPanel.anchorMin = BL;
            workPanel.anchorMax = TR;
            workPanel.GetComponent<Image>().raycastTarget = true;
            var card = Panel(workPanel, "Work order", Mid, 0, 0, 462, 349, Cream, 32, true);
            card.GetComponent<Image>().raycastTarget = true;
            if (siteModel && !InOffice && page == Page.Home)
            {
                var viewport = (RectTransform)root;
                float x = Mathf.Max(0,viewport.rect.width*.5f-252);
                card.anchoredPosition = Vector2.right*x;
                float zoom = herd.Data.work.kind == ZooWorkKind.Habitat ? 8.4f : 6.8f;
                float shift = Mathf.Min(490, 2*x)/Mathf.Max(1,viewport.rect.width);
                Fly(siteModel.transform.position + Vector3.right*(zoom*view.aspect*shift),zoom,false);
            }
            bool guided = herd.Data.work.tutorial;
            if (!guided)
            {
                Action(workPanel, HideConstruction);
                ButtonAt(card,"Close construction","",ZooIcon.Cross,186,130,49,49,Mist,Forest,HideConstruction,18);
            }
            Copy(card, Word("공사 중  ·  한 번에 한 곳", "Construction  ·  One site at a time"),
                0,130,315,35,18,Forest,TextAnchor.MiddleCenter);
            Copy(card, ConstructionLabel(),0,86,390,50,29,Ink,TextAnchor.MiddleCenter);
            var meter = Panel(card, "Time remaining", Mid,0,20,397,69,Forest,19,true);
            Glyph(meter,ZooIcon.Clock,-158,5,29,Honey);
            Copy(meter, FirstBuildPaused ? Word("시간 정지", "Clock paused") :
                Word("남은 게임 시간","Game time left"),-66,5,133,31,19,Cream);
            workClock = Copy(meter,"",89,5,159,38,26,Honey,TextAnchor.MiddleRight);
            workFill = WorkFill(Panel(meter, "Progress", Mid,0,-20,338,7,new Color32(77,129,107,255),4,true), Honey);
            workHint = Copy(card,"",0,-47,410,51,17,Forest,TextAnchor.MiddleCenter);
            workRush = ButtonAt(card,"Finish construction","",ZooIcon.Upgrade,0,-113,394,68,Honey,Ink,()=>CompleteWork(true),21);
            UpdateWorkPanel(herd.Store.Now);
            if (guided) ZooSpotlight.Focus(root,(RectTransform)workRush.transform.parent,false);
        }

        void HideConstruction()
        {
            if (!workPanel) return;
            ZooSpotlight.Clear(workPanel.parent);
            workPanel.gameObject.SetActive(false);
            Destroy(workPanel.gameObject);
            workPanel = null;
        }

        void UpdateWorkPanel(long now)
        {
            if (!workPanel) return;
            var data = herd.Data;
            int price = data.RushPrice(now);
            workClock.text = GameClockText(data.WorkRemaining(now));
            SetWorkProgress(workFill, now);
            workHint.text = FirstBuildPaused ?
                Word("첫 개장 전에는 게임 시간이 멈춰 있어요.\n아래 ‘즉시 완공’을 눌러 무료로 마쳐 주세요.",
                    "The clock is paused until opening day.\nTap Finish now to complete this for free.") :
                data.work.tutorial ? Word("첫 공사 안내에서는 무료로 완공할 수 있어요.", "Finish for free during this lesson.") :
                Word($"보유 다이아 {data.diamonds:N0}개   ·   게임 1분당 1개",
                    $"{data.diamonds:N0} diamonds available  ·  1 per game minute");
            workRush.text = Word($"즉시 완공   ·   다이아 {price}개", $"Finish now   ·   {price} diamonds");
            Style(workRush,Honey,Ink,price <= data.diamonds);
        }

        void CompleteWork(bool rush)
        {
            var job = herd.Data.work;
            string renovation = herd.Data.renovationHabitat;
            if (!herd.Store.FinishWork(rush))
            {
                if (workPanel) workHint.text = herd.Data.diamonds < herd.Data.RushPrice(herd.Store.Now) ?
                    Word("다이아가 부족해요", "Not enough diamonds") : SaveError;
                else if (!completionRetry) Notify(SaveError);
                completionRetry = true;
                return;
            }
            completionRetry = false;
            HideConstruction();
            ClearSite();
            if (!job.Active)
            {
                exhibits.Refresh(herd.Pen(renovation));
                completedExhibit = renovation;
            }
            else if (job.kind == ZooWorkKind.Habitat)
            {
                Reveal(herd.Pen(job.target));
                placement.SetExhibits(herd);
                overlay.Rebuild();
                guests.Rebuild();
            }
            else if (job.kind == ZooWorkKind.PortUpgrade) guests.UpdatePort();
            else if (job.Kiosk) guests.RefreshShops();
            else if (job.kind is ZooWorkKind.Shelter or ZooWorkKind.Office) guests.Rebuild();
            if (InOffice && !Shopping && !officeTransition)
            {
                if (job.kind == ZooWorkKind.OfficeExpansion) ResumeOffice();
                else RefreshTeam();
                OfficeNote(WorkName(job) + Word(" 완료", " complete"));
            }
            UpdateLifeUI();
            if (job.tutorial && job.kind == ZooWorkKind.Habitat) { ExplainHunt(); return; }
            if (job.kind == ZooWorkKind.Shelter && !InOffice && !Shopping && !editing && page==Page.Home)
            {
                OfferShelterGuide();
                if (parkGuide) return;
            }
            if (job.Active && !InOffice) Notify(WorkName(job) + Word(" 완료", " complete"));
        }

        void RefreshTradingWork(ZooWork prior)
        {
            if (!prior.AffectsTrading || herd.Data.work.Active) return;
            HideConstruction();
            ClearSite();
            if (prior.Kiosk) guests.RefreshShops();
            else guests.UpdatePort();
        }

        void ClearSite()
        {
            if (siteModel) Destroy(siteModel);
            if (siteMesh) Destroy(siteMesh);
            if (sitePaint) Destroy(sitePaint);
            if (sitePalette) Destroy(sitePalette);
            siteModel = null;
            siteRoot = null;
            siteType = ZooWorkKind.None;
        }

        void SyncSite()
        {
            var data = herd.Data;
            var job = data.work;
            if (!data.HasWork) { if (siteModel) ClearSite(); return; }
            bool interior = InOffice && (job.Machine || job.kind == ZooWorkKind.OfficeExpansion);
            var root = interior ? officeRoom.ConstructionRoot : map.transform;
            if (siteModel && siteRoot == root && siteType == job.kind) return;
            ClearSite();
            Vector3 center;
            ZooPen workPen = null;
            float radius;
            if (interior)
            {
                center = root.TransformPoint(job.Machine ? ZooOfficeRoom.IncubatorPosition(job.slot) : Vector3.zero);
                radius = job.Machine ? 1.48f : 2.6f;
            }
            else if (!job.Active || job.kind == ZooWorkKind.Habitat)
            {
                var pen = herd.Pen(job.Active ? job.target : data.renovationHabitat);
                workPen = pen;
                center = pen.Region.transform.TransformPoint(pen.Centre);
                radius = map.hexRadius;
            }
            else if (job.Kiosk) { center = guests.Roads.KioskPosition(job.cell); radius = 1.35f; }
            else if (job.kind == ZooWorkKind.PortUpgrade) { center = guests.Harbor.TicketPoint; radius = 2.3f; }
            else
            {
                var kind = job.kind == ZooWorkKind.Shelter ? MapFacilityKind.Shelter : MapFacilityKind.StaffOffice;
                var item = placement.Items.FirstOrDefault(i=>i.facility && i.facility.kind==kind);
                if (item==null) return;
                center = item.Position;
                radius = map.hexRadius * (kind==MapFacilityKind.Shelter ? 1.02f : 1.44f);
            }
            siteRoot = root;
            siteType = job.kind;
            siteModel = new GameObject("Construction barriers",typeof(MeshFilter),typeof(MeshRenderer)) { layer=root.gameObject.layer };
            siteModel.transform.SetParent(root,false);
            siteModel.transform.position = center + Vector3.up*.04f;
            var builder = new ZooGuestArt.Builder();
            BuildBarriers(builder, radius, workPen, job.Active);
            siteMesh = builder.Bake("Striped rails and safety cones");
            sitePalette = builder.Palette;
            sitePaint = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Worksite" };
            sitePaint.SetTexture("_BaseMap",sitePalette);
            sitePaint.SetFloat("_Smoothness",.13f);
            siteModel.GetComponent<MeshFilter>().sharedMesh = siteMesh;
            siteModel.GetComponent<MeshRenderer>().sharedMaterial = sitePaint;
        }

        static void BuildBarriers(ZooGuestArt.Builder builder, float radius, ZooPen pen, bool installing)
        {
            const int amber=0xffb72f, orange=0xff6425, white=0xfff6d6, navy=0x29434c;
            float height=Mathf.Clamp(radius*.34f,.66f,1.22f);
            int count = pen?.Circuit.Bays.Count ?? 6;
            for (int edge=0; edge<count; ++edge)
            {
                Vector3 end = Quaternion.Euler(0,edge*60,0)*Vector3.right*radius;
                Vector3 next = Quaternion.Euler(0,60,0)*end;
                if (pen != null)
                {
                    // Match the actual boundary, including concave water edges.
                    // Leave operational viewing windows clear during an upgrade.
                    var bay = pen.Circuit.Bays[edge];
                    if (!installing && (bay.gate || bay.lookout || bay == pen.KeeperBay)) continue;
                    var rotation = pen.Region.transform.rotation;
                    end = rotation * (bay.start - pen.Centre + .41f * bay.normal);
                    next = rotation * (bay.end - pen.Centre + .41f * bay.normal);
                }
                Vector3 p = Vector3.Lerp(end,next,.14f), q = Vector3.Lerp(end,next,.86f);
                void Post(Vector3 foot)
                {
                    builder.Box(foot+Vector3.up*.066f,.29f,.13f,.29f,navy);
                    builder.Box(foot+Vector3.up*(height*.53f),.13f,height,.13f,amber);
                    builder.Disc(foot+Vector3.up*height,.105f,.105f,.108f,orange);
                }
                Post(p); Post(q);
                var top = Vector3.up * (height*.74f);
                int pieces = 2 * Mathf.Clamp(Mathf.RoundToInt(radius*.63f),2,9) + 1;
                for (int i=0;i<pieces;i++)
                    builder.Beam(top+Vector3.Lerp(p,q,(float)i/pieces),top+Vector3.Lerp(p,q,(float)(i+1)/pieces),
                        .12f,height*.29f,i%2==0 ? orange : white);
                builder.Beam(p+top*.52f,q+top*.52f,.09f,.09f,navy);
                if (pen != null && edge % 2 != 0) continue;
                var cone=end*1.025f;
                builder.Box(cone+Vector3.up*.04f,.36f,.08f,.36f,navy);
                builder.Disc(cone+Vector3.up*.08f,.16f,.16f,.19f,orange,8,.69f);
                builder.Disc(cone+Vector3.up*.27f,.11f,.11f,.11f,white,8,.68f);
                builder.Disc(cone+Vector3.up*.38f,.075f,.075f,.15f,orange,8,.47f);
            }
        }
    }
}
