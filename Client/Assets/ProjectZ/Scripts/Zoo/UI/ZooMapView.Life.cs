using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        ZooHerd herd;
        int selectedIndex;
        ZooAnimal Current => herd != null && selectedIndex >= 0 && selectedIndex < herd.Data.animals.Count
            ? herd.Data.animals[selectedIndex] : null;
        readonly Dictionary<ZooAnimal, ZooResident> actors = new Dictionary<ZooAnimal, ZooResident>();
        ZooPen grass;
        ZooResident resident, preview;
        LineRenderer marker;
        Vector3 spot;
        ZooHerd.Reject issue;
        bool following, savingEnabled, flying, hasReturn;
        float flightStart, initialZoom, finalZoom, returnZoom, checkpoint;
        Vector3 initialFocus, finalFocus, returnFocus;
        long lastSecond;
        ZooResident.Activity lastActivity;
        string SaveError => Word("저장하지 못했습니다. 저장 공간을 확인해 주세요", "Save failed. Check free storage.");

        void StartLife()
        {
            if (!zooCatalog || !zooTable) return;
            try
            {
                var species = new ZooSpecies(zooCatalog, zooTable);
                ZooPlacement.PrepareLand(map);
                var store = new ZooStore(ZooTravel.ParkPath, species, map.GetHabitats());
                store.Load();
                var data = store.Data;
                placement = new ZooPlacement(map);
                placement.Restore(store);
                paving = new ZooParkPaving(map, placement.HasAuthoredRoads);
                overlay = new ZooPlacementOverlay(map, placement, paving);
                herd = new ZooHerd(store, species, map);
                exhibits = new ZooExhibits(herd, map);
                grass = herd.Pens.First(p => p.Region.environment == HabitatEnvironment.Grassland && p.Region.initiallyUnlocked);
                activePen = Destination(Current);
                foreach (var pen in herd.Pens)
                {
                    if (herd.Count(pen) > pen.Region.capacity) throw new InvalidDataException("Too many residents");
                    if (herd.IsOpen(pen)) Reveal(pen);
                }
                placement.SetExhibits(herd);
                overlay.CreateLandscape();
                overlay.Rebuild();
                foreach (var animal in data.animals.Where(a => a.Exhibited))
                    if (herd.Check(animal, Destination(animal), animal.Offset) != ZooHerd.Reject.None)
                        throw new InvalidDataException("Saved animal is outside its habitat");
                foreach (var animal in data.animals.Where(a => a.Exhibited))
                    actors.Add(animal, ZooResident.Spawn(herd, animal, Destination(animal), rabbitEat, rabbitGreet));
                if (Current != null) actors.TryGetValue(Current, out resident);
                guests = new ZooVisitors(view, map, herd, placement, actors, Receipt, () =>
                {
                    if (switchingScene) parkSaveFailed = true;
                    else Notify(SaveError);
                });
                data.Settle(herd.Store.Now);
                CreateLifeUI();
                savingEnabled = true;
                checkpoint = Time.unscaledTime + 20;
                if (store.Recovered) Notify(Word("백업에서 동물원을 복구했어요", "Zoo restored from backup"));
                completedExhibit = store.RenovatedOnLoad;
            }
            catch (Exception ex)
            {
                Debug.LogError("Zoo save disabled. Original preserved. " + ex, this);
                if (lifeUI) lifeUI.gameObject.SetActive(false);
                var problem = Label(Word("동물원을 불러오지 못해 저장과 편집을 중지했습니다", "Load failed. Saving and editing disabled."),
                    610, 50, Ink, Warning, null);
                Anchor(problem, Bottom, new Vector2(0, 132));
                editButton.transform.parent.GetComponent<UnityEngine.UI.Button>().interactable = false;
            }
        }

        void SaveLife()
        {
            // Depart() saved the shared snapshot before loading the hunting scene.
            if (!savingEnabled || switchingScene) return;
            herd.Data.Settle(herd.Store.Now);
            if (!herd.Store.Save() && note) Notify(SaveError);
            checkpoint = Time.unscaledTime + 20;
        }

        void OnApplicationPause(bool paused)
        {
            OfflinePause(paused);
            if (paused) SaveLife();
        }
        void OnApplicationQuit() { SaveLife(); savingEnabled = false; }

        void Notify(string message, float seconds = 2.55f, ZooAnimal animal = null)
        {
            if (InOffice && !Shopping && officeMessage) { OfficeNote(message); return; }
            if (lastWidth > 0 && storageButton) FitParkHud(lastWidth);
            toast.text = message;
            ZooPortraits.ShowSex(toast, animal?.Female);
            noteUntil = Time.unscaledTime + seconds;
            note.gameObject.SetActive(true);
        }

        void Fly(Vector3 destination, float zoom, bool frame = true)
        {
            if (frame)
            {
                if (!hasReturn)
                {
                    returnFocus = navigation.focus;
                    returnZoom = view.orthographicSize;
                    hasReturn = true;
                }
                destination += ShowCardOnLeft ? -FrameOffset(zoom) : FrameOffset(zoom);
            }
            initialFocus = navigation.focus;
            initialZoom = view.orthographicSize;
            finalZoom = zoom;
            finalFocus = new Vector3(destination.x, 0, destination.z);
            flightStart = Time.unscaledTime;
            flying = true;
            UpdateButtons(false, false);
        }

        float PenZoom(bool picking)
        {
            float freeWidth = narrow ? 1 : 1 - Mathf.Min(.37f, 412f / Mathf.Max(lastWidth, 1));
            bool tour = page == Page.Pen || page == Page.Renovate;
            float width = activePen.Region.environment == HabitatEnvironment.Grassland ? 6.25f : 8.8f;
            float fit = (width + (tour ? 2.9f : 0)) / (view.aspect * freeWidth);
            float zoom = activePen.Region.environment == HabitatEnvironment.Grassland ? picking ? 5.9f : 6.7f : 8.2f;
            return Mathf.Max(zoom + (tour ? 1.35f : 0), fit);
        }

        Vector3 FrameOffset(float zoom)
        {
            return narrow ? Vector3.back * zoom * .55f : Vector3.right * zoom * view.aspect * Mathf.Min(.37f, 412f / Mathf.Max(lastWidth, 1));
        }

        void SelectAnimal(ZooAnimal animal)
        {
            SetCurrent(animal);
            Visit(Page.Animal);
        }

        void Visit(Page next)
        {
            if (!savingEnabled || editing || offer != null || Shopping || parkGuide || FirstReturnOpen || herd.Data.FirstHunt) return;
            if (herd.Data.NeedsLand || InOffice || officeTransition) return;
            if (GuidingCare && next != (Pending > 0 ? Page.Place : Page.Pen)) return;
            if ((next is Page.Team or Page.Staff) && !herd.Data.IsInstalled(MapFacilityKind.StaffOffice))
            {
                OpenProduct(MapFacilityKind.StaffOffice);
                return;
            }
            if (next == Page.Team) { OpenOffice(); return; }
            if (next == Page.Animal && Current == null) { OpenRecords(); return; }
            if (next != Page.Renovate) EndRenovation();
            if (next != Page.Place) CancelPreview();
            if (next != Page.Site) ClearShopPreview();
            if (next == Page.Animal) activePen = Destination(Current);
            if (page == Page.Home) cardStart = Time.unscaledTime;
            page = next;
            RefreshDirectory();
            tracking = following = false;
            Show(details, false);
            Show(editButton, false);
            note.gameObject.SetActive(false);
            if (page == Page.Pen || page == Page.Renovate || page == Page.Place ||
                (page == Page.Arrivals || page == Page.Animal && !resident) && herd.IsOpen(activePen))
                Fly(activePen.Region.transform.TransformPoint(activePen.Centre), PenZoom(page == Page.Place));
            if (page == Page.Animal && resident)
            {
                if (!OpeningShowActive && !herd.Data.AnimalsAsleep)
                {
                    resident.GreetOwner(-view.transform.forward);
                    Respond(ZooIcon.Heart);
                }
                Fly(resident.transform.position, navigation.minZoom);
                following = true;
            }
            UpdateLifeUI();
        }

        void CloseJournal()
        {
            if (parkGuide || GuidingCare && page is Page.Place or Page.Pen) return;
            bool restore = hasReturn;
            Close();
            if (restore) Fly(returnFocus, returnZoom, false);
        }

        void Dismiss()
        {
            if (!savingEnabled) return;
            CloseBondPanel();
            EndRenovation();
            ClearShopPreview();
            CancelOffer();
            CancelPreview();
            following = flying = hasReturn = false;
            page = Page.Home;
            RefreshDirectory();
            UpdateLifeUI();
        }

        void StartPlacement() => StartPlacementIn(Destination(Current));

        void StartPlacementIn(ZooPen pen)
        {
            if (Current == null) return;
            activePen = pen;
            if (NeedsShelterPayment(Current)) { OpenShelterBill(); return; }
            if (Availability(Current, pen) != ZooHerd.Reject.None)
            {
                if (Current.pending || Current.Sheltered) BrowseArrivals(Current.Sheltered);
                else Notify(Word("배치할 수 있는 사육장을 선택하세요","Choose a suitable habitat"));
                return;
            }
            Visit(Page.Place);
            if (resident) { resident.Paused = true; resident.gameObject.SetActive(false); }
            preview = ZooResident.Spawn(herd, Current, activePen, rabbitEat, rabbitGreet, true);
            marker = new GameObject("Footprint").AddComponent<LineRenderer>();
            marker.transform.SetParent(preview.transform, false);
            marker.useWorldSpace = false;
            marker.loop = true;
            marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker.receiveShadows = false;
            marker.alignment = LineAlignment.TransformZ;
            marker.transform.localRotation = Quaternion.Euler(90,0,0);
            marker.startWidth = marker.endWidth = .095f;
            marker.positionCount = 54;
            for (int i = 0; i < marker.positionCount; i++)
            {
                float a = 2 * Mathf.PI * i / marker.positionCount;
                marker.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * (herd.Radius(Current) + .15f) + Vector3.back * .08f);
            }
            PreviewAnimal(Current.habitatId == PenId ? Current.Offset : herd.Suggest(Current, activePen));
        }

        void CancelAnimalPlacement()
        {
            if (GuidingCare) return;
            if (Current != null && (Current.pending || Current.Sheltered))
                BrowseArrivals(Current.Sheltered);
            else if (page == Page.ChoosePen && Current != null) SelectAnimal(Current);
            else CloseJournal();
        }

        void CancelPreview()
        {
            if (!preview) return;
            preview.gameObject.SetActive(false);
            Destroy(preview.gameObject);
            preview = null;
            if (resident) { resident.gameObject.SetActive(true); resident.Paused = false; }
        }

        void PlacementTap(Vector2 screen)
        {
            var ray = view.ScreenPointToRay(screen);
            var root = activePen.Region.transform;
            if (!new Plane(root.up, root.position).Raycast(ray, out float distance)) return;
            PreviewAnimal(root.InverseTransformPoint(ray.GetPoint(distance)));
        }

        void PreviewAnimal(Vector3 local)
        {
            local.y = 0;
            spot = local;
            issue = herd.Check(Current, activePen, spot);
            marker.sharedMaterial = issue == ZooHerd.Reject.None ? layout.allowed : layout.blocked;
            preview.transform.SetLocalPositionAndRotation(local, Quaternion.Euler(0,205,0));
            preview.GetComponentInChildren<Animator>(true).gameObject.SetActive(issue == ZooHerd.Reject.None);
            UpdateLifeUI();
        }

        int lastGuidedPlacement = -1;

        void ConfirmAnimal()
        {
            if (FirstReturnOpen || !preview || GuidingCare && lastGuidedPlacement == Time.frameCount) return;
            bool moving = Current.Exhibited, wasPending = Current.pending, wasSheltered = Current.Sheltered;
            issue = herd.Place(Current, activePen, spot);
            if (issue != ZooHerd.Reject.None)
            {
                if (issue == ZooHerd.Reject.ShelterDebt)
                {
                    CancelAnimalPlacement();
                    OpenShelterBill();
                    return;
                }
                if (issue == ZooHerd.Reject.Save) { issue = ZooHerd.Reject.None; Notify(SaveError); }
                UpdateLifeUI();
                return;
            }
            CancelPreview();
            exhibits.Refresh(activePen);
            if (resident)
            {
                var previous = resident.Pen;
                resident.Relocate(activePen);
                if (previous != activePen) exhibits.Refresh(previous);
            }
            else
            {
                resident = ZooResident.Spawn(herd, Current, activePen, rabbitEat, rabbitGreet);
                actors.Add(Current, resident);
            }
            guests.RefreshExhibits();
            resident.React();
            if (wasPending && GuidingCare)
            {
                lastGuidedPlacement = Time.frameCount;
                if (Pending > 0) Dismiss();
                ResumeFirstReturn(false);
                return;
            }
            if ((wasPending || wasSheltered) && Pending > 0)
            {
                var placed = Current;
                NextArrival();
                Notify(Word($"{NameOf(placed)} 배치 완료    ·    남은 동물 {Pending}마리", $"{NameOf(placed)} placed   ·   {Pending} left"), animal: placed);
                return;
            }
            if (!herd.Data.parkOpened && guests.CanWelcomeGuests)
            {
                CloseJournal();
                Notify(Word("준비 완료! 개장하기를 눌러 첫 손님을 맞아 보세요", "Ready! Open the zoo to welcome your first visitors."), 4);
                return;
            }
            if (wasPending) CloseJournal();
            else Visit(Page.Pen);
            Respond(ZooIcon.Heart);
            Notify(moving ? Word(PenName + "에 배치했어요", "Placed in " + PenName) : Word(PenName + "에 도착했어요!", "Welcome home!"));
        }

        void AdvanceFlight(float now)
        {
            float t = Mathf.Clamp01((now - flightStart) / .45f);
            float eased = t * t * (3 - 2 * t);
            navigation.focus = Vector3.Lerp(initialFocus, finalFocus, eased);
            view.orthographicSize = Mathf.Lerp(initialZoom, finalZoom, eased);
            navigation.ApplyView();
            if (t >= 1) flying = false;
        }

        int lastUnpaidCount;

        void TickLife()
        {
            if (!savingEnabled) return;
            if (workFromMarket && !Shopping && !officeTransition && !switchingScene)
            {
                workFromMarket = false;
                WorkStarted();
            }
            TickFieldKeepers();
            LayoutLife();
            if (FirstReturnOpen) FitFirstReturn();
            AnimateGold();
            long second = herd.Store.Now;
            if (second != lastSecond && !herd.Store.SettleShelterFees()) Notify(SaveError);
            if (!editing) guests.Tick(Time.deltaTime);
            float now = Time.unscaledTime;
            if (second != lastSecond)
            {
                // Also retry a failed write at opening before another care round.
                if (!herd.Store.SettleWages() || !herd.Store.AutoCare(out _)) Notify(SaveError);
                int unpaid = herd.Data.UnpaidStaff;
                if (unpaid > lastUnpaidCount)
                    Notify(Word($"일당 미납으로 {unpaid}명이 업무를 멈췄어요. 사무실에서 지급해 주세요.",
                        $"{unpaid} staff stopped working. Pay their wages in the office."), 5);
                lastUnpaidCount = unpaid;
                if (page == Page.Roster) RefreshCareRows(second);
                TickRenovation(second);
                SyncSite();
            }
            foreach (var actor in actors.Values) actor.Advance(Time.deltaTime);
            if (page == Page.Place && actors.Count > 0 && preview)
            {
                var status = herd.Check(Current, activePen, spot);
                if (issue != status) PreviewAnimal(spot);
            }
            if (second != lastSecond || (resident && (page == Page.Animal || page == Page.Pen) && lastActivity != resident.Current))
            {
                herd.Data.Settle(second);
                UpdateLifeUI();
                lastSecond = second;
                if (resident) lastActivity = resident.Current;
            }
            if (now > checkpoint) SaveLife();
            if (editing) return;
            if (Shopping)
            {
                market?.Tick();
                return;
            }
            if (workPanel)
            {
                if (flying && !InOffice) AdvanceFlight(now);
                return;
            }
            if (HuntReceiptOpen) return;
            if (!GuidebookOpen && !parkGuide && !FirstStepsActive && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (ShelterBillOpen) CloseShelterBill();
                else if (BondPanelOpen) BackFromBond();
                else if (storageShade) CloseStorage();
                else if (hiringShade) BackFromRecruitment();
                else if (hudMenu && hudMenu.gameObject.activeSelf) HideParkMenu();
                else if (offer != null) CancelOffer();
                else if (page == Page.Team) CloseOffice();
                else if (page is Page.Place or Page.ChoosePen) CancelAnimalPlacement();
                else if (page != Page.Home) CloseJournal();
                else Close();
            }
            if (hiringShade) LayoutRecruitment();
            if (page == Page.Team) { if (!officeTransition) TickOffice(); return; }
            if (note.gameObject.activeSelf && now >= noteUntil) note.gameObject.SetActive(false);
            if (completedExhibit != null && !note.gameObject.activeSelf && offer == null && !switchingScene)
            {
                AnnounceRenovation(completedExhibit);
                completedExhibit = null;
            }
            if (card.gameObject.activeSelf)
            {
                float t = Mathf.Clamp01((now - cardStart) / .21f);
                var side = ShowCardOnLeft ? Vector2.left : Vector2.right;
                card.anchorMin = card.anchorMax = narrow ? Bottom : Mid + side * .5f;
                var p = narrow ? new Vector2(0, 108 + card.sizeDelta.y * card.localScale.y / 2) : -210 * side;
                card.anchoredPosition = p + (narrow ? Vector2.down : side) * (28f * (1-t) * (1-t));
            }
            if (flying) AdvanceFlight(now);
            else if (following && resident)
            {
                var target = resident.transform.position + FrameOffset(view.orthographicSize);
                target.y = 0;
                navigation.focus = Vector3.Lerp(navigation.focus, target, 1 - Mathf.Exp(-8 * Time.unscaledDeltaTime));
                navigation.ApplyView();
            }
            PositionReaction();
        }
    }
}
