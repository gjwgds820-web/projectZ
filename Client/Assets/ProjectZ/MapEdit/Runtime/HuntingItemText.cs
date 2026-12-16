using Kind = ProjectZ.MapEdit.HuntingFieldItemKind;

namespace ProjectZ.MapEdit
{
    // Customer-facing names and descriptions never change the saved variant IDs.
    internal static class HuntingItemText
    {
        internal static string RopeEffect(NdsRopeGrade grade, bool ko)
        {
            int durability = NdsRopeRules.Maximum(grade);
            int stage = (int)NdsCaptureStage.Mega;
            while (stage > 1 && NdsRopeRules.DamageRate(grade, (NdsCaptureStage)stage, 1, 100) == 0) stage--;
            return ko ? $"1~{stage}단계 동물 포획  ·  내구도 {durability:N0}" :
                $"Animal stages 1–{stage}  ·  Durability {durability:N0}";
        }

        internal static string AmmoEffect(HuntingGunId id, bool ko)
        {
            int min = HuntingGunKit.StopTicks(id, 1) / 60;
            int max = HuntingGunKit.StopTicks(id, 3) / 60;
            string duration = ko ? $"{min}~{max}초 정지" : $"Pauses for {min}–{max}s";
            string bonus = id switch
            {
                HuntingGunId.RapidAlpha or HuntingGunId.RapidBeta => ko ? "짧은 대기 시간" : "Short cooldown",
                HuntingGunId.SleepAlpha or HuntingGunId.SleepBeta => ko ? "잠들 수 있어요" : "May cause sleep",
                HuntingGunId.StunAlpha or HuntingGunId.StunBeta => ko ? "마비될 수 있어요" : "May stun",
                HuntingGunId.ScatterAlpha or HuntingGunId.ScatterBeta => ko ? "여러 동물에 적용" : "Multiple targets",
                HuntingGunId.StunScatterAlpha or HuntingGunId.StunScatterBeta => ko ? "여러 동물이 마비될 수 있어요" : "May stun multiple targets",
                _ => ko ? "동물마다 시간이 달라요" : "Varies by animal"
            };
            return duration + "  ·  " + bonus;
        }

        internal static (string name, string effect) Field(Kind kind, bool ko)
        {
            (string, string) Text(string name, string effect, string en, string description)
                => ko ? (name, effect) : (en, description);

            return kind switch
            {
                Kind.Meat => Text("신선한 고기", "근처의 배고픈 동물을 유인해요",
                    "Fresh Meat", "Attracts hungry animals nearby"),
                Kind.LargeMeat => Text("왕고기", "신선한 고기보다 유인 반경과 양이 2배예요",
                    "Jumbo Meat", "Twice the lure radius and food of fresh meat"),
                Kind.PoisonMeat => Text("독버섯 고기", "먹은 동물이 중독돼 느려질 수 있어요",
                    "Toadstool Meat", "May slow animals that eat it"),
                Kind.ParalysisMeat => Text("마비 고기", "먹은 동물이 잠시 후 마비될 수 있어요",
                    "Stun Meat", "May stun animals shortly after eating"),
                Kind.Decoy => Text("오리 인형", "움직이며 주변 동물의 관심을 끌어요",
                    "Toy Duck", "Moves to attract nearby animals"),
                Kind.DecoyEV => Text("로봇 오리", "오리 인형보다 유인 확률이 높아요",
                    "Robo Duck", "Higher lure chance than the toy duck"),
                Kind.LightAlpha => Text("노란 유인등", "밤에 노란빛을 좋아하는 동물을 유인해요",
                    "Amber Lantern", "Attracts animals drawn to yellow light at night"),
                Kind.LightBeta => Text("파란 유인등", "밤에 푸른빛을 좋아하는 동물을 유인해요",
                    "Blue Lantern", "Attracts animals drawn to blue light at night"),

                Kind.BlastTrap => Text("충격 함정", "주변 동물의 체력을 줄여요",
                    "Pulse Trap", "Reduces the health of nearby animals"),
                Kind.SleepTrap => Text("수면 함정", "주변 동물의 체력을 줄이고 재울 수 있어요",
                    "Sleep Trap", "Reduces health and may cause sleep"),
                Kind.StunTrap => Text("마비 함정", "주변 동물의 체력을 줄이고 마비시킬 수 있어요",
                    "Stun Trap", "Reduces health and may stun nearby animals"),
                Kind.FlashBomb => Text("섬광 함정", "넓은 범위의 동물이 눈부심을 느낄 수 있어요",
                    "Flash Trap", "May dazzle animals in a wide area"),
                Kind.NormalMine => Text("발판 함정", "발판에 닿으면 동물의 체력이 줄어요",
                    "Paw Pad", "Reduces health on contact"),
                Kind.HugeMine => Text("대형 발판 함정", "발판이 넓고 체력을 더 많이 줄일 수 있어요",
                    "Jumbo Paw Pad", "A larger pad with greater potential health loss"),
                Kind.CaptureTrap => Text("포획 캡슐", "들어온 동물 한 마리를 붙잡아요",
                    "Catch Pod", "Holds one animal that enters the pod"),
                Kind.DigiPrison => Text("포획 큐브", "캡슐보다 넓은 범위에서 한 마리를 붙잡아요",
                    "Catch Cube", "Holds one animal in a larger area than the pod"),

                Kind.NormalAlpha => Text("반동 와이어", "닿은 동물을 뒤로 밀어내요",
                    "Bounce Wire", "Pushes animals back on contact"),
                Kind.NormalBeta => Text("긴 반동 와이어", "동물을 뒤로 밀어내요  ·  최대 길이 2배",
                    "Long Bounce Wire", "Pushes animals back  ·  Double length"),
                Kind.MagnetAlpha => Text("자석 와이어", "닿은 동물을 잠시 붙잡아요",
                    "Magnet Wire", "Briefly holds animals on contact"),
                Kind.MagnetBeta => Text("긴 자석 와이어", "동물을 잠시 붙잡아요  ·  최대 길이 2배",
                    "Long Magnet Wire", "Briefly holds animals  ·  Double length"),
                Kind.SparkAlpha => Text("번개 와이어", "체력을 줄이고 감전시킬 수 있어요",
                    "Spark Wire", "Reduces health and may cause shock"),
                Kind.SparkBeta => Text("긴 번개 와이어", "체력 감소와 감전 효과  ·  최대 길이 2배",
                    "Long Spark Wire", "Health loss and shock chance  ·  Double length"),
                _ => (string.Empty, string.Empty)
            };
        }
    }
}
