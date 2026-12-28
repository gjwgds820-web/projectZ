using System.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // A null egg means the player is switching the shared nursery assignment.
        void ChooseNurseryKeeper(ZooEgg egg)
        {
            if (!OfficeInputReady || !InspectingIncubator) return;
            var data = herd.Data;
            var current = data.NurseryKeeper;
            var candidates = data.keepers.Where(k => !k.IsJanitor).ToArray();
            if (data.applicants.Count > 0 || candidates.Length == 0)
            {
                CloseIncubator();
                officeInfo = true;
                officeFocus = null;
                RefreshTeam();
                OfficeNote(data.applicants.Count > 0 ? Word("먼저 진행 중인 채용을 마쳐 주세요.", "Finish the current recruitment first.") :
                    Word("부화소를 맡을 사육사를 채용해 주세요.", "Hire a keeper for the nursery."));
                return;
            }

            int slot = selectedIncubator;
            var unit = ViewedIncubator;
            long now = herd.Store.Now;
            string heading = egg == null ? Word("부화소 담당 변경", "Change nursery keeper") :
                Word("부화소 담당 선택", "Choose a nursery keeper");
            int extra = Mathf.Max(0, (candidates.Length + 1) / 2 - 3) * 97;
            float top = extra * .5f;
            RecruitmentPanel(688, 538 + extra, true);
            var panel = hiringPanel;
            Copy(panel, heading, -49, 220 + top, 510, 46, 28, Ink);
            Copy(panel, Word("한 명이 모든 부화기를 맡아요. 사육장 업무는 잠시 내려놓아요.\n09시부터 20시까지 근무한 시간만 반영해요.",
                "One keeper covers all incubators and temporarily leaves their habitat.\nOnly time on duty between 09:00 and 20:00 counts."),
                0, 153 + top, 624, 68, 19, Forest, TextAnchor.MiddleCenter);
            for (int i = 0; i < candidates.Length; ++i)
            {
                var person = candidates[i];
                bool selected = person == current;
                bool eligible = data.CanTendEggs(person, now) && (!selected || egg != null);
                var tile = Panel(panel, "Nursery keeper " + i, Mid, 309 * (i % 2) - 154, top + 60 - 97 * (i / 2), 299, 88,
                    !eligible ? Mist : selected ? Forest : Color.white, 19, true);
                var face = At(tile, "Portrait", Mid, -103, 0, 66, 66).gameObject.AddComponent<ZooKeeperPortrait>();
                face.Set(person.female, person.style, person.grade);
                Copy(tile, person.name + "  ·  " + KeeperGrade(person.grade), 34, 16, 192, 36, 20,
                    !eligible ? Faded : selected ? Cream : Ink);
                string status = selected && !person.Unpaid ? Word("현재 담당", "Assigned") : OfficeStatus(person, now);
                if (!person.Unpaid && !person.OnLeave(now) && !data.HasDaylightShift(person, now))
                    status = Word("주간 근무 없음", "Night shift");
                Copy(tile, status + Word($"  ·  스트레스 {person.Stress(now, data.RestSeconds)}%",
                    $"  ·  Stress {person.Stress(now, data.RestSeconds)}%"), 34, -17, 193, 29, 16,
                    !eligible ? Faded : selected ? Honey : Forest);
                if (!eligible) continue;
                tile.GetComponent<ZooPlate>().raycastTarget = true;
                Action(tile, () =>
                {
                    string task = egg == null ? Word("모든 부화기의 담당자가 변경돼요.", "Changes the keeper for all incubators.") :
                        Word("선택한 알의 부화를 시작해요.", "Start incubating the selected egg.");
                    string effect = string.IsNullOrEmpty(person.habitatId) ?
                        Word("휴식·휴가 중에는 시간이 멈춰요. 터치는 가능해요.", "Time pauses during breaks and leave. Taps still count.") :
                        Word("기존 사육장은 다른 사육사에게 배정할 수 있어요.", "Another keeper can cover this keeper's previous habitat.");
                    if (!data.HasDaylightShift(person, herd.Store.Now))
                        effect = Word("주간 근무가 없어 부화 시간이 멈춰요.\n낮에 직원 목록에서 10분 휴가를 보내 주세요.",
                            "Night shift pauses incubation. Grant 10 minutes of leave from Staff during daylight.");
                    ConfirmRecruitment(Word($"{person.name} 담당 지정", $"Assign {person.name}"), task, effect,
                        egg == null ? Word("담당 변경", "Reassign") : Word("부화 시작", "Incubate"), () =>
                        {
                            bool saved = slot == selectedIncubator && ViewedIncubator == unit &&
                                (egg == null ? herd.Store.ChangeNurseryKeeper(person) : herd.Store.StartIncubation(slot, egg, person));
                            HideRecruitment();
                            if (!saved) { OfficeNote(SaveError); return; }
                            selectedEgg = null;
                            nurseryPage = NurseryPage.Main;
                            RefreshTeam();
                            OfficeNote(Word($"{person.name} 사육사가 부화소를 맡았어요.", $"{person.name} now tends the nursery."));
                        });
                });
            }
            bool night = candidates.Any(k => !data.HasDaylightShift(k, now));
            Copy(panel, night ? Word("주간 근무가 없으면 낮에 직원 목록에서 휴가를 보내세요. 10분 뒤에 근무를 시작해요.",
                    "Night shift only? Grant leave from Staff during daylight. A new shift starts 10 minutes later.")
                : Word("마지막 동물을 받으면 원래 사육장이 비어 있을 때 복귀해요.",
                    "After the last hatchling is claimed, the keeper returns if their habitat is vacant."),
                0, -218 - top, 626, 54, 17, Faded, TextAnchor.MiddleCenter);
        }
    }
}
