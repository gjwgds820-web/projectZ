#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform consoleRoot, consoleBox;
        InputField consoleCommand;
        Text consoleResponse;
        bool ConsoleOpen => consoleRoot && consoleRoot.gameObject.activeSelf;
        int activatedAt;
        string previousCheat;
        const string ConsoleGuide = "skip 30m   ·   skip 2h   ·   skip 1d   ·   morning      시간 이동 / 다음 개장\n" +
            "guests   ·   boat      여객선 / 동물 수송선 즉시 입항\n" +
            "eggs   ·   hatch 1   ·   hatch all      테스트 알 지급 / 부화 완료\n" +
            "gold 5000   ·   dia 100   ·   status      재화 추가 / 운영 상태";

        // One game hour is five real minutes. No user-supplied code is evaluated.
        static bool ParseSkip(string value, out long seconds)
        {
            seconds = 0;
            if (string.IsNullOrEmpty(value)) return false;
            char suffix = value[value.Length - 1];
            long scale = suffix switch { 'd' => ZooVisits.SecondsPerDay, 'h' => 60*ZooVisits.SecondsPerMinute,
                'm' => ZooVisits.SecondsPerMinute, 's' => ZooVisits.SecondsPerMinute, _ => char.IsDigit(suffix) ? ZooVisits.SecondsPerMinute : 0 };
            string digits = char.IsDigit(suffix) ? value : value.Substring(0,value.Length-1);
            if (scale <= 0 || !int.TryParse(digits,out int amount) || amount < 1) return false;
            seconds = scale * amount;
            if (suffix == 's')
            {
                // Only accept whole simulation ticks, never round up a short skip.
                if (seconds % 60 != 0) return false;
                seconds /= 60;
            }
            return seconds <= 84 * ZooVisits.SecondsPerDay;
        }

        internal string RunCheat(string text)
        {
            var args = (text ?? "").Trim().ToLowerInvariant().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
            if (args.Length == 0 || args[0] == "help") return "모두 게임 시간입니다. 분(m), 시간(h), 일(d), 초(s, 12초 단위)를 사용하세요.";
            if (args.Length > 2) return "인수를 확인해 주세요.";
            string argument = args.Length > 1 ? args[1] : "";
            var store = herd.Store;
            var zoo = herd.Data;
            var clock = zoo.visits;
            if (args[0] == "status") return $"{clock.DayNumber}일차 {clock.MinuteOfDay/60:00}:{clock.MinuteOfDay%60:00}  ·  {zoo.Gold:N0} G  ·  직원 {zoo.keepers.Count}명  ·  입장 {clock.admissions:N0}명";
            if (switchingScene || Shopping || editing || officeTransition || OpeningShowActive || store.AwayPending ||
                OperationsOpen || GuidebookOpen || parkGuide || FirstReturnOpen || offer != null || hiringShade || ShelterBillOpen)
                return "진행 중인 화면을 닫은 뒤 실행해 주세요.";
            bool noArgument = argument.Length == 0;
            switch (args[0])
            {
                case "gold": case "dia": case "diamond":
                    if (!int.TryParse(argument,out int add) || add < 1 || add > 10000000) return "1~10,000,000 사이의 수량이 필요합니다.";
                    bool gem = args[0] != "gold";
                    if (!store.TestWallet(gem,add)) return "첫 사육장을 준비하거나 잔액을 확인해 주세요.";
                    UpdateLifeUI();
                    return gem ? $"다이아 {zoo.diamonds:N0}개" : $"보유 골드 {zoo.Gold:N0} G";
                case "time": case "skip": case "morning" when noArgument:
                    if (!zoo.parkOpened) return "개장 이후에 시간을 이동할 수 있습니다.";
                    long seconds;
                    if (args[0] == "morning") seconds = (long)Math.Ceiling(ZooVisits.SecondsPerDay - clock.playSeconds % ZooVisits.SecondsPerDay);
                    else if (!ParseSkip(argument,out seconds)) return "skip 30m / 2h / 1d   ·   게임 초는 12초 단위, 최대 84일";
                    var priorWork = zoo.work;
                    long trip = clock.voyage;
                    if (!store.TestSkip(seconds, id => guests.Roads.CanView(herd.Pen(id),herd),
                        k => guests.Roads.CanBuild(k.cell), out var income, guests.Harbor, id => herd.Pen(id))) return "시간 이동 실패 · 저장 상태를 확인해 주세요.";
                    RefreshTradingWork(priorWork);
                    guests.ResumeAfterAbsence(trip);
                    TickRenovation(store.Now);
                    lastSecond = -1;
                    UpdateLifeUI();
                    if (InOffice) RefreshTeam();
                    return $"{clock.DayNumber}일차 {clock.MinuteOfDay/60:00}:{clock.MinuteOfDay%60:00}  ·  손님 {income.visitors}명  ·  영업 수입 {income.Total-income.shelterPayment:N0} G  ·  돌봄 {income.cared}마리";
                case "guests" when noArgument: case "ferry" when noArgument:
                    if (InOffice || page != Page.Home) return "동물원 메인 화면에서 실행해 주세요.";
                    if (!clock.OpenNow) return "폐장 시간입니다. morning으로 다음 개장까지 이동할 수 있습니다.";
                    if (!guests.TestPassengers()) return "승하선과 발권이 끝난 뒤 동물, 길 연결, 운송료를 확인해 주세요.";
                    Fly(guests.Harbor.Landing,8.8f,false);
                    CloseConsole();
                    return "여객선 입항";
                case "boat" when noArgument: case "trader" when noArgument:
                    if (!zoo.parkOpened || InOffice || page != Page.Home) return "개장 후 동물원 메인 화면에서 실행해 주세요.";
                    if (merchantBoat || !store.TestAnimalBoat()) return "이미 입항 중인 동물 수송선이 있습니다.";
                    CloseConsole();
                    TickTradingBoat(true);
                    if (merchantBoat)
                    {
                        merchantTrip = Time.unscaledTime - 2.4f;
                        TickTradingBoat(false);
                    }
                    return "동물 수송선 입항";
                case "eggs" when noArgument:
                    if (!store.GrantTestEggs()) return "직원 사무실과 보유 알 수를 확인해 주세요.";
                    if (InOffice) RefreshTeam();
                    return $"테스트 알 지급 완료  ·  보유 {zoo.eggs.Count}개";
                case "hatch":
                    int number = 0;
                    if (argument != "all" && (!int.TryParse(argument,out number) || number < 1 || number > 3))
                        return "hatch 1 / hatch 2 / hatch 3 / hatch all";
                    if (!store.TestHatch(number)) return "해당 부화기의 알과 담당 사육사를 확인해 주세요.";
                    if (InOffice) RefreshTeam();
                    return "부화 완료  ·  부화기에서 동물을 받아 주세요.";
                default: return "알 수 없는 명령입니다. 위 명령 목록을 확인해 주세요.";
            }
        }

        void CloseConsole()
        {
            if (!consoleRoot) return;
            consoleCommand.DeactivateInputField();
            consoleRoot.gameObject.SetActive(false);
            tracking = false;
        }

        void ExecuteConsole()
        {
            string command = consoleCommand.text.Trim().Trim((char)96);
            previousCheat = command;
            string result = RunCheat(command);
            consoleResponse.text = result;
            consoleCommand.text = "";
            if (ConsoleOpen) consoleCommand.ActivateInputField();
        }

        void CreateConsole()
        {
            var layer = new GameObject("Project Z development console",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            layer.transform.SetParent(transform,false);
            var overlay = layer.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 32700;
            var scaler=layer.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440,810);
            scaler.matchWidthOrHeight=.5f;
            consoleRoot=layer.GetComponent<RectTransform>();
            var dark=Panel(consoleRoot,"Console blocker",Mid,0,0,0,0,new Color(0,.04f,.04f,.67f),0,true);
            dark.anchorMin=BL; dark.anchorMax=TR;
            dark.GetComponent<ZooPlate>().raycastTarget=true;
            var box=consoleBox=Panel(consoleRoot,"Console",Mid,0,0,908,478,Ink,30);
            Copy(box,"PROJECT Z     /     개발 콘솔", -42,185,710,51,28,Mint);
            ButtonAt(box,"Close console","",ZooIcon.Cross,393,185,54,54,Mist,Forest,CloseConsole);
            var hints=Copy(box,ConsoleGuide,0,61,801,163,21,Cream);
            hints.lineSpacing=1.25f;
            consoleResponse=Copy(box,"테스트 저장에 반영됩니다.   ↑  이전 명령     Esc  닫기",0,-60,800,66,19,Honey);
            var input=Panel(box,"Command",Mid,-83,-157,642,72,Cream,14,true);
            input.GetComponent<ZooPlate>().raycastTarget=true;
            var value=Copy(input,"",0,0,597,58,24,Ink);
            value.supportRichText=false;
            consoleCommand=input.gameObject.AddComponent<InputField>();
            consoleCommand.textComponent=value;
            consoleCommand.targetGraphic=input.GetComponent<ZooPlate>();
            consoleCommand.characterLimit=64;
            consoleCommand.lineType=InputField.LineType.SingleLine;
            ButtonAt(box,"Execute","실행",ZooIcon.Arrow,330,-157,146,72,Honey,Ink,ExecuteConsole,21);
        }

        bool UpdateCheatConsole()
        {
            var keys=Keyboard.current;
            if (!savingEnabled || keys == null || !herd.Store.Data.parkOpened && parkGuide) return false;
            if (keys.backquoteKey.wasPressedThisFrame)
            {
                if (ConsoleOpen) CloseConsole();
                else
                {
                    if (!consoleRoot) CreateConsole();
                    consoleRoot.gameObject.SetActive(true);
                    activatedAt=Time.frameCount;
                    consoleCommand.text="";
                    consoleCommand.ActivateInputField();
                    tracking=false;
                }
                return true;
            }
            if (!ConsoleOpen) return false;
            consoleBox.localScale=Vector3.one*Mathf.Min(1, (consoleRoot.rect.width-36)/908, (consoleRoot.rect.height-36)/478);
            if (activatedAt != Time.frameCount)
            {
                if (keys.escapeKey.wasPressedThisFrame) CloseConsole();
                else if (keys.upArrowKey.wasPressedThisFrame)
                {
                    consoleCommand.text=previousCheat ?? "";
                    consoleCommand.MoveTextEnd(false);
                }
                else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) ExecuteConsole();
            }
            return true;
        }
    }
}
#endif
