using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform bondShade, bondBox, bondRename;
        Text bondName, bondLevel, bondPerk, bondTreat, bondBall, bondFollow, bondCost;
        Text renameBonus, renameHint, renameSave;
        int previewAffection;
        InputField bondInput;
        ZooAnimal bonded;
        bool BondPanelOpen => bondShade != null;

        void CreateBondShade()
        {
            tracking = false;
            bonded = Current;
            bondShade = Panel(lifeUI, "Animal interaction", Mid, 0, 0, 0, 0, new Color(.03f, .12f, .10f, .16f), 0, true);
            bondShade.anchorMin = BL;
            bondShade.anchorMax = TR;
            bondShade.GetComponent<Image>().raycastTarget = true;
            Action(bondShade, BackFromBond);
            card.gameObject.SetActive(false);
        }

        void OpenBondPanel()
        {
            if (OpeningShowActive || BondPanelOpen || page != Page.Animal || !resident || !Current.Exhibited) return;
            CreateBondShade();
            bondBox = Panel(bondShade, "Time together", Right, -215, 0, 386, 508, Cream, 32);
            Action(bondBox, () => { });
            var close = Panel(bondBox, "Close", Mid, 152, 212, 46, 46, Mist, 22);
            Glyph(close, ZooIcon.Cross, 0, 0, 23, Forest);
            Action(close, BackFromBond);
            Glyph(bondBox, ZooIcon.Heart, -147, 208, 34, Danger);
            bondName = Copy(bondBox, AnimalName, -1, 210, 239, 45, 29, Ink);
            var overview = Panel(bondBox, "Affinity", Mid, 0, 129, 338, 86, Mist, 21, true);
            bondLevel = Copy(overview, "", 0, 15, 312, 32, 20, Forest, TextAnchor.MiddleCenter);
            bondPerk = Copy(overview, "", 0, -17, 312, 28, 16, Emerald, TextAnchor.MiddleCenter);
            bondTreat = ButtonAt(bondBox, "Snack", "", ZooIcon.Carrot, -87, 41, 164, 58, Honey, Ink,
                () => PersonalCare(ZooBondAction.Snack), 19);
            bondBall = ButtonAt(bondBox, "Ball", "", ZooIcon.Star, 87, 41, 164, 58, Honey, Ink,
                () => PersonalCare(ZooBondAction.Ball), 19);
            Copy(bondBox, Word("포만 +20% · 친밀도 +2", "Food +20% · Bond +2"), -87, -7, 169, 29, 15, Faded, TextAnchor.MiddleCenter);
            Copy(bondBox, Word("공 쫓기 · 친밀도 +1", "Chase  ·  Bond +1"), 87, -7, 169, 29, 15, Faded, TextAnchor.MiddleCenter);
            ButtonAt(bondBox, "Rename", Word("이름 변경","Rename"), ZooIcon.Edit, -87, -67, 164, 53, Mist, Forest, BeginRename, 19);
            bondFollow = ButtonAt(bondBox, "Follow", "", ZooIcon.Focus, 87, -67, 164, 53, Mist, Forest, ToggleFollow, 19);
            ButtonAt(bondBox, "Snapshot", Word("사진 촬영","Take photo"), ZooIcon.Focus, -87, -139, 164, 58, Emerald, Color.white, StartBondPhoto, 19);
            albumButton = ButtonAt(bondBox, "Album", "", ZooIcon.Grid, 87, -139, 164, 58, Mist, Forest, OpenBondAlbum, 18);
            RefreshAlbumCaption();
            bondCost = Copy(bondBox, "", 0, -206, 324, 36, 17, Faded, TextAnchor.MiddleCenter);
            RefreshBondPanel(herd.Store.Now);
        }

        void RefreshBondPanel(long now)
        {
            if (Current != bonded || OpeningShowActive || (bondBox && (!resident || !bonded.Exhibited || page != Page.Animal)))
            {
                CloseBondPanel();
                return;
            }
            if (bondRename)
            {
                float height = bondRename.rect.height;
                float fit = Mathf.Min(1, (safe.rect.height - 30) / height, (safe.rect.width - 26) / bondRename.rect.width);
                bondRename.localScale = Vector3.one * fit;
                bondRename.anchoredPosition = new Vector2(0, Mathf.Min(79, (safe.rect.height - height * fit) / 2 - 12));
                if (previewAffection != bonded.affection) RefreshNamingBonus();
                return;
            }
            float scale = Mathf.Min(1, (safe.rect.height - 30) / 508, (safe.rect.width - 26) / 386);
            bondBox.localScale = Vector3.one * scale;
            bondBox.anchoredPosition = new Vector2(-193 * scale - 16, 0);
            if (photoViewer) FitBondPhoto();
            int bond = bonded.affection;
            bondName.text = AnimalName;
            ZooPortraits.ShowSex(bondName, bonded.Female);
            bondLevel.text = Word($"친밀도 {bond} / 100    포만감 {bonded.Fullness(now)}%",
                $"Bond {bond} / 100    Fullness {bonded.Fullness(now)}%");
            bondLevel.color = bonded.Hungry(now) ? Danger : Forest;
            bool sleeping = herd.Data.AnimalsAsleep;
            bondPerk.text = sleeping ? SleepStatus : bond >= ZooAnimal.HappyBond ? Word("애교를 부리며 두 번 뛰어요", "Greets you with two happy hops") :
                bond >= ZooAnimal.ApproachBond ? Word("다가와요   ·   친밀도 60에 애교", "Comes closer   ·   Happy hops at 60") :
                bond >= ZooAnimal.LookAtBond ? Word("눈을 맞춰요   ·   친밀도 30에 다가오기", "Faces you   ·   Comes closer at 30") :
                Word("친밀도 10에 눈 맞추기 해금", "Eye contact unlocks at bond 10");
            long treat = bonded.BondRemaining(ZooBondAction.Snack, now);
            long play = bonded.BondRemaining(ZooBondAction.Ball, now);
            bool funds = herd.Data.Gold >= ZooStore.BondCost;
            bool canTreat = !sleeping && funds && treat == 0;
            bool canPlay = !sleeping && funds && play == 0;
            string fee = $"{ZooStore.BondCost:N0} G";
            Change(bondTreat, Word("특별 간식", "Treat") + "\n" + fee,
                ZooIcon.Carrot, canTreat ? Honey : Mist, canTreat ? Ink : Faded, canTreat);
            Change(bondBall, Word("공놀이", "Play ball") + "\n" + fee,
                ZooIcon.Star, canPlay ? Honey : Mist, canPlay ? Ink : Faded, canPlay);
            bondCost.color = sleeping || treat > 0 || funds ? Forest : Danger;
            bondCost.text = sleeping ? Word("일어나면 간식과 공놀이를 할 수 있어요", "Treats and play resume after sleep") :
                treat > 0 ? Word("다음 교감까지  ", "Next activity in  ") + GameClockText(treat) :
                funds ? Word("한 번에 한 가지 활동을 선택해 주세요", "Choose one activity at a time") :
                Word($"교감하려면 {fee}가 필요해요", $"You need {fee} per activity");
            Change(bondFollow, following ? Word("추적 끄기","Unfollow") : Word("따라가기","Follow"), ZooIcon.Focus, Mist, Forest);
        }

        void ToggleFollow()
        {
            following = !following;
            if (following) Fly(resident.transform.position, navigation.minZoom);
            else flying = false;
            BackFromBond();
        }

        void BackFromBond()
        {
            if (photoViewer) { CloseBondAlbum(); return; }
            if (bondRename && bondBox)
            {
                bondRename.gameObject.SetActive(false);
                Destroy(bondRename.gameObject);
                bondRename = null;
                bondBox.gameObject.SetActive(true);
                UpdateLifeUI();
                return;
            }
            CloseBondPanel();
            UpdateLifeUI();
        }

        void CloseBondPanel()
        {
            if (!bondShade) return;
            CloseBondAlbum();
            bondShade.gameObject.SetActive(false);
            Destroy(bondShade.gameObject);
            bonded = null;
            bondShade = bondBox = bondRename = null;
            tracking = false;
        }

        // Shelter and arrival cards can rename their selected animal without a world actor.
        void OpenAnimalRename()
        {
            if (OpeningShowActive || BondPanelOpen || shutter || Current == null || !savingEnabled) return;
            CreateBondShade();
            BeginRename();
        }

        void BeginRename()
        {
            if (!bondShade || bondRename || shutter || Current != bonded) return;
            if (bondBox) bondBox.gameObject.SetActive(false);
            bondRename = Panel(bondShade, "Name editor", Mid, 0, 79, 440, 358, Cream, 29);
            Action(bondRename, () => { });
            Copy(bondRename, Word("이름 변경", "Rename"), -100, 134, 180, 44, 26, Ink);
            var wallet = Panel(bondRename, "Diamonds", Mid, 101, 134, 178, 40, Forest, 20, true);
            Glyph(wallet, ZooIcon.Diamond, -64, 0, 25, Mint);
            Copy(wallet, Word($"보유 {herd.Data.diamonds:N0}개", $"{herd.Data.diamonds:N0} gems"), 15, 0, 130, 32, 18, Cream, TextAnchor.MiddleCenter);
            string identity = AnimalName + "  " + AnimalRef;
            if (bonded.namedByPlayer) identity += "   ·   " + SpeciesName(bonded.prefabKey);
            var currentName = Copy(bondRename, identity, 0, 87, 382, 32, 18, Forest, TextAnchor.MiddleCenter);
            ZooPortraits.ShowSex(currentName, bonded.Female);
            var input = Panel(bondRename, "New name", Mid, 0, 35, 380, 60, Mist, 15);
            var label = Copy(input, "", 0, 0, 352, 55, 24, Ink, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = false;
            label.supportRichText = false;
            bondInput = input.gameObject.AddComponent<InputField>();
            bondInput.targetGraphic = input.GetComponent<Image>();
            bondInput.textComponent = label;
            bondInput.characterLimit = ZooAnimal.NicknameLength;
            bondInput.text = AnimalName;
            renameBonus = Copy(bondRename, "", 0, -22, 382, 32, 18, Emerald, TextAnchor.MiddleCenter);
            RefreshNamingBonus();
            renameHint = Copy(bondRename, "", 0, -57, 389, 34, 17, Faded, TextAnchor.MiddleCenter, false);
            ButtonAt(bondRename, "Cancel", Word("취소", "Cancel"), ZooIcon.Cross, -119, -120, 142, 56, Mist, Forest, BackFromBond);
            renameSave = ButtonAt(bondRename, "Save",
                Word($"다이아 {ZooStore.RenameGems}개로 변경", $"Rename for {ZooStore.RenameGems} gems"),
                ZooIcon.Diamond, 79, -120, 222, 56, Emerald, Color.white, SaveNickname, 19);
            bondInput.onValueChanged.AddListener(_ => ValidateNickname());
            ValidateNickname();
            RefreshBondPanel(herd.Store.Now);
            bondInput.Select();
            bondInput.ActivateInputField();
        }

        void RefreshNamingBonus()
        {
            previewAffection = bonded.affection;
            int gain = bonded.NamingBonus;
            renameBonus.text = gain > 0
                ? Word($"첫 이름 보너스   ·   친밀도 +{gain}   ({previewAffection} → {previewAffection + gain})",
                    $"First name   ·   Bond +{gain}   ({previewAffection} → {previewAffection + gain})")
                : previewAffection == 100 ? Word("친밀도 최대   ·   100 / 100", "Max bond   ·   100 / 100")
                : Word("다시 이름을 바꿔도 친밀도는 그대로예요", "Renaming again keeps the same bond");
        }

        bool ValidateNickname()
        {
            if (!bondRename || Current != bonded) return false;
            string name = ZooAnimal.CleanNickname(bondInput.text);
            long balance = herd.Data.diamonds;
            bool same = name == AnimalName || name == ZooAnimal.CleanNickname(bonded.name);
            bool ready = name != null && !same && balance >= ZooStore.RenameGems;
            renameHint.color = name == null || balance < ZooStore.RenameGems ? Danger : ready ? Forest : Faded;
            renameHint.text = name == null ? Word("글자나 숫자가 들어간 이름을 입력해 주세요", "Include a letter or number") :
                balance < ZooStore.RenameGems ? Word("이름을 바꾸려면 다이아가 더 필요해요", "Not enough gems to rename") :
                same ? Word($"새 이름을 {ZooAnimal.NicknameLength}자 이내로 입력해 주세요", $"Enter a new name of up to {ZooAnimal.NicknameLength} characters") :
                Word($"변경 후 다이아 {balance - ZooStore.RenameGems:N0}개", $"{balance - ZooStore.RenameGems:N0} gems left after renaming");
            Change(renameSave, renameSave.text, ZooIcon.Diamond, ready ? Emerald : Mist, ready ? Color.white : Faded, ready);
            return ready;
        }

        void SaveNickname()
        {
            if (!ValidateNickname()) return;
            int before = bonded.affection;
            if (!herd.Store.RenameAnimal(bonded, bondInput.text))
            {
                renameHint.color = Danger;
                renameHint.text = SaveError;
                return;
            }
            int gained = bonded.affection - before;
            if (resident && resident.Animal == bonded) resident.gameObject.name = bonded.name;
            BackFromBond();
            Notify(gained > 0 ? Word($"이름을 지었어요   ·   친밀도 +{gained}", $"Name set   ·   Bond +{gained}")
                : Word("이름을 변경했어요", "Name changed"));
        }

        void PersonalCare(ZooBondAction action)
        {
            if (!bondShade || herd.Data.AnimalsAsleep || bonded?.Exhibited != true || Current != bonded || !resident ||
                bonded.BondRemaining(action, herd.Store.Now) > 0) return;
            if (herd.Data.Gold < ZooStore.BondCost) { RefreshBondPanel(herd.Store.Now); return; }
            int previous = bonded.affection;
            if (!herd.Store.BondWith(bonded, action)) { BackFromBond(); Notify(SaveError); return; }
            int delta = bonded.affection - previous;
            bool snack = action == ZooBondAction.Snack;
            var actor = resident;
            BackFromBond();
            following = true;
            Fly(actor.transform.position, navigation.minZoom);
            StartCoroutine(AnimatePersonalCare(actor, snack));
            Respond(snack ? ZooIcon.Carrot : ZooIcon.Heart);
            string effect = snack ? Word("특별 간식", "Special treat") : Word("공놀이", "Play time");
            Notify(effect + Word("   ·   친밀도 ", "   ·   Bond ") + (delta > 0 ? "+" + delta : "MAX") +
                $"   ·   −{ZooStore.BondCost:N0} G");
        }

        IEnumerator AnimatePersonalCare(ZooResident actor, bool snack)
        {
            var pen = actor.Pen.Region.transform;
            var direction = -view.transform.forward;
            var local = pen.InverseTransformDirection(direction);
            local.y = 0;
            local.Normalize();
            var start = actor.Animal.Offset;
            var destination = snack ? start : actor.GreetOwner(direction, true);
            float size = Mathf.Clamp(herd.Radius(actor.Animal) * .85f, .32f, .88f);
            if (snack) actor.AcceptFeed(pen.TransformPoint(start + local * size));
            var prop = guests.BondProp(pen, snack);
            float life = snack ? 2.35f : 3.35f;
            try
            {
                for (float t = 0; t < life && actor && !herd.Data.AnimalsAsleep && actor.Pen.Region.transform == pen && prop; t += Time.deltaTime)
                {
                    float travel = Mathf.Clamp01(t / .85f);
                    float fade = Mathf.Clamp01((life - t) / .42f);
                    float radius = snack ? .08f : .215f;
                    float bounce = .55f * Mathf.Abs(Mathf.Sin(t * 8)) * Mathf.Exp(-1.1f * t);
                    var at = Vector3.Lerp(start, destination, 1 - (1 - travel) * (1 - travel)) + local * size;
                    prop.localPosition = at + Vector3.up * (radius + bounce);
                    prop.localRotation = Quaternion.Euler(0, 24, 285 * travel);
                    prop.localScale = Vector3.one * (snack ? 2 : 1) * fade;
                    yield return null;
                }
            }
            finally { if (prop) Destroy(prop.gameObject); }
        }
    }
}
