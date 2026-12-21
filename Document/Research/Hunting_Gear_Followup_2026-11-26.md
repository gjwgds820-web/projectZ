# 사냥 장비 후속 검토 — 2026-11-26

프로그래머 작업 기록입니다. 사용자 제공 YDIK ROM의 SHA-256을 `nds_static.NdsRom`에서 확인했습니다. 아래 원본 근거는 명령·표의 정적 분석이며, 원본 전체 플레이나 Unity 플레이 통과를 뜻하지 않습니다.

## 이번 반영

- 먹이 유인 반경을 ProjectZ 월드 6/12에서 원본 픽셀 단위 128/256의 `WorldDistance` 변환으로 교체했습니다. 범위 끝점은 제외합니다. 음식 반응 클래스 0/1=90%, 2=50%, 3=0%는 Agent 담당 변경과 연결됩니다.
- 마비 고기를 먹으면 기존 즉시 5초 마비 대신 Agent의 `EatParalysisMeat` 경로를 사용합니다. 반응 검사 후 2초 지연, 20~29초 마비이며 먹이 소비·포만감 처리는 기존대로 한 번 수행합니다.
- 슬립 폭탄은 family8 저항 검사 후 피로 80% 처리, 스턴 폭탄은 family10 검사 후 20~29초 마비를 사용합니다. 총의 피격 정지가 없는 경우에도 Agent API가 즉시 후속 상태를 시작합니다.
- 플래시 폭탄은 family11 클래스 0/1에서 70%, 2/3에서 0%이며 성공 시 10~29초 시야 방해를 적용합니다. 70%는 난수 0..99 중 0..69를 수락하는 경계입니다.
- Inspector에서 더 이상 적용되지 않는 일반 유인 반경·일괄 5초 상태 지속시간 필드를 제거했습니다. 와이어의 유효 배치 확인 후 교체와 실패 시 기존 와이어 보존은 유지합니다.

## 총 재발사 카운터 정정 근거

원본 `0x02125CC4`의 `0x02125CD0..CE0`은 총 컨트롤러의 **단일 +0x38 카운터**를 읽습니다. 양수이면 1을 빼고, 그 결과가 0이어도 이번 호출에서는 즉시 반환합니다. 기존 ProjectZ의 총별 카운터 배열은 이 공유 상태와 달랐습니다.

| 발사 계열 | 초기 카운터 | 다음 발사 가능한 호출 간격 |
| --- | ---: | ---: |
| 핸드/슬립/스턴 | 30 | 31 |
| 래피드 | 5 | 6 |
| 산탄/스턴 산탄 | 60 | 61 |

카운터 초기화 `0x02125D38..D68`이 탄약 검사 `0x02125D8C`보다 먼저 실행되므로 빈 탄창 발사 시도도 대기시간을 시작합니다. 무기를 바꿔도 남은 공유 대기시간은 유지하며, 탄약만 총별로 관리합니다. `CooldownTicks`는 원본 카운터 값 30/5/60을 유지하고 `RetryIntervalTicks`는 실제 다음 호출 경계 31/6/61을 제공합니다. 월드 시간 환산은 기존 60Hz 규칙을 사용합니다.

기존 139개 검사 중 총 교체 직후 별도 총의 즉시 발사를 허용하던 기대값을 이 근거에 맞게 수정했습니다. 새 검사는 12×12 교체 조합, 12총×200회 정수 카운터 추적, 감소하여 0이 되는 호출, 빈 탄창 후 다른 총 선택을 포함합니다. 정수 추적은 위 명령의 독립 참조 모델이며 ARM 실행 건수로 세지 않습니다.

## 플래시 추가 근거

- `0x02112310..2368`: family11 조회, 클래스에서 1을 뺀 뒤 최소 0으로 제한, 폭탄 표의 효과 열 조회.
- `0x020C9230 + 3*20`: 플래시 행의 확률은 `[70, 0, 0]`입니다.
- `0x0211237C..2390`: `random(20) + 10`, 그 결과에 60을 곱해 틱 지속시간을 만듭니다.
- `Document/Tools/verify_nds_gear_followup.py`는 위 ROM 명령 및 값이 바뀌지 않았는지 검사합니다. 실제 실행한 결과는 `Document/Validation/Nds_Gear_Followup_2026-11-26.json`에 저장됩니다.

## 검증 도구와 제한

- `validate_hunting_managed.py --suite guns`: 컴파일된 실제 총 코드의 재고·공유 대기시간 검사.
- `validate_hunting_managed.py --suite field`: 컴파일된 실제 필드 코드의 22종 범위, 플래시 전체 확률 경계, HP100 미만·정수 나눗셈·가족별 피해 검사.
- Unity 메뉴 `Tools/Project Z/Wildlife/Validate Native Field States (Play Mode)`: 실제 `ApplyItem` 경로의 폭탄/먹이 상태 12개 검사. 배치·물리·와이어는 별도 배치 검사에 속합니다. 실제 실행 여부는 최신 검증 보고서를 확인해야 합니다.
- `NativeSpecialEffectsVerified`와 `NativeFieldTableVerified`는 여전히 false입니다. 산탄의 세 번째 이벤트 payload 바이트, 10개 시각 슬롯이 차 있을 때의 제한, 난수 스트림, 음식 재검사 빈도·최근접 선택, 필드 재고/수명/폭발 모양·도화선 일부, 원본 종과 ProjectZ 동물의 반응 매핑은 전체 대응 완료로 판정하지 않습니다.
- 구속 중인 대상에게 폭탄 후속 효과가 적용되는 원본 상태 분기는 아직 확인하지 못했습니다. 기존 총 후속 상태의 구속/포획 완료 대상 가드는 임의로 제거하지 않았습니다.


## Second native trace: field radius, flash damage and RNG

The earlier percentage language describes threshold bytes, not a uniform RNG distribution.
The native generator has103 cyclic raw outputs and the wrapper scales `(limit-1)*raw/102`.
Gun and bomb sleep class2 use raw stream178 parity; stun class2 uses stream179 parity.
Classes0/1/3 do not consume this parity draw. Flash/light/decoy compare `NextScaled(32767)%100`.
Production gun scatter offsets now use raw streams178/179 `%32-16`.

- `0x021121A0..0x021121EC`: native circular field test excludes the exact radius edge.
- Ordinary explosion event53 supplies radius96 and enters damage state15 on a hit.
- All16 flash event55 handlers supply radius256 and call the status helper directly.
  Flash does not enter the explosion HP-damage state, even though its catalog retains unused40/20/10 values.
- Production field handler now uses those radii and applies zero explosion HP damage for Flash.
- `verify_nds_field_events.py`:2,012 actual native ARM radius cases passed;16 flash dispatch branches
  and sleep/stun RNG call sites passed static checks. This does not execute the full native game.
- Updated Unity `HuntingFieldEffectsValidation` uses deterministic native seeds, checks status durations,
  ordinary/flash inside-outside limits, and Flash HP preservation. Actual current-source Play result
  belongs to the root validation run; this research note does not assert that it has already passed.

## Additional confirmed gaps awaiting the next patch

- Food selection at `0x021129A8..0x02112A54` runs its interest decision after the counter exceeds60:
  once per61 native updates, `raw178%100 < threshold`. Success is sticky until fullness exceeds half.
- `0x02112B20..0x02112C4C` selects the nearest eligible item among10 food slots, then targets foodX±16.
- FoodController `0x02116A80..0x02116B50` has no time-to-live decrement. It removes food when portions reach0.
- Food portions initialize to16, or32 for LargeMeat (`0x02116E7C..0x02116E90`). Placement capacity is10.
- Native eating consumes a stage-specific bite on animation phase1 entry (`0x02113B94..0x02113D4C`),
  not the entire placed object on first contact. That exact animation cadence remains to be mapped.
- ParalysisMeat schedules120 ticks for every resistance class except3 (`0x02113CA8`), not a class2 coin flip.
- PoisonMeat uses raw179%100 against its100/50/0 table (`0x02113C58..0x02113C88`).
- Light attraction chooses a roaming destination within ±100 units on both axes of its source
  (`0x021125B8..0x021125EC`); direct movement into the light is not native behavior.

Bomb timing remains unresolved as a complete model:10 bomb slots share controller counter+0x10.
One ordinary bomb passes setup1 +241 +6 +6 updates before event53 (254 updates). Concurrent bombs
interleave that shared counter. Flash additionally waits for a screen-fade completion before event55.
Do not replace all of this with a per-item254-tick constant and call it verified.

Scatter byte2 is genuinely not initialized by `0x02125A78..0x02125CBC` before event46 dispatch.
The ordinary handler explicitly writes that byte. It requires caller/stack/dispatcher evidence;
its value must not be invented. Ten native visual slots gate pellet evaluation and also remain open.


## Food patch and independent ARM verification

Production field logic now retains food until its16/32 portions are eaten, rejects an11th placement
without spending inventory, selects the nearest available food, and approaches its side16 units away.
The actor owns the61-tick raw178 interest decision and sticky flag, pausing it while hidden/disabled
by field or capture states. Eating consumes the stage-specific amount, not the full item.
`HuntingFieldEffectsValidation` now checks these contracts in the real production methods.
The former60-second expiration assertion was replaced with the confirmed persistent-food contract.

`verify_nds_field_events.py` executes the actual nearest-food ARM loop for1,000 randomized ten-slot layouts.
All passed; slots at exactly the actor center are deliberately excluded because native code uses0 as
its no-distance sentinel. Current ProjectZ handles a coincident position as nearest; this is a known
edge adaptation, not verified native behavior. Native animation-phase bite timing is still pending.

## Scatter event dispatch finding

`0x02065910 -> 0x02063BD8 -> 0x02043424` forwards event46 without normalizing payload byte2.
The dispatcher copies four bytes, including the uninitialized scatter byte2. Its pending event slot
rejects an equal/lower event number while its priority byte is128. Consequently multiple pellets
hitting the same animal before its update do not apply multiple gun status handlers.
An independent ARM execution verified768 dispatch cases (all256 possible byte2 values, first46,
repeat46 rejection, higher53 acceptance). This is a production gun correction for the next source round.
The verified total in `Nds_Field_Events_2026-11-26.json` is3,780 ARM cases, not full-game tests.
