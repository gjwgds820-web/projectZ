# 기획자 독립 채점 — 반복10

**73/100 — PASS42 / FAIL0 / 미검증15. 팀장 최종 검토 대상이 아닙니다.**

실제32그룹28PASS/4FAIL, UTC 2026-11-26T06:50:55.1531928Z. Runtime `acad89b0-bc4a-48ef-b202-093b06faa3ab`, Editor `c4bfea45-6373-41de-81af-39a0609bce97`.

배점·검증범위는 유지하고 R8 원본 추정 오류 정정 기록을 보존합니다. ZIP130개 source/PDB118개 일치 및 QA_10_Execution_Reports 고정사본을 확인했습니다.11차 수정/실행은 반영하지 않습니다.

9차의 공유 Area controller 등록 오염과 비활성 eater 정리를 보완한 뒤 새 실제PASS를 인정했습니다. 남은4개 로프 실패는 fixture 기대/참조 문제로 진단됐지만, 그 뒤의 내구파단·HP0·메모리용량·실제mouse 검사가 실행되지 않아 전부 합격으로 간주하지 않았습니다.

## 분야별 점수

| 분야 | 점수 |
|---|---:|
| 빌드·씬·재시작 | 8/10 |
| 둘러싸기 입력 | 8/10 |
| 로프 계산·실제 적용 | 6/20 |
| HP·손·메모리 용량 | 8/10 |
| 이동·은신 | 10/10 |
| 총 | 10/12 |
| 필드 장비 | 8/8 |
| 세션·시간·저장 | 6/8 |
| 생성 규칙 | 6/7 |
| 입력·HUD | 3/5 |

## 고정57조건

| ID | 점수 | 상태 | 판단 |
|---|---:|---|---|
| B1 | 2/2 | PASS | Runtime acad89b0이 실제 Unity에 로드됐습니다. ZIP130개 source hash와 PDB118개 문서 체크섬이 일치합니다. |
| B2 | 2/2 | PASS | Editor c4bfea45로32개 통합 그룹을 실행했습니다.28PASS/4FAIL이며 실패4개는 로프 후반 조건에 반영합니다. |
| B3 | 2/2 | PASS | 실제 StartHunt/초기spawn profile이 정상이며 SessionValidation이 원본 Area의3개 controller참조를 보존/복원하도록 고쳤습니다. 현재 검사 전후 등록 유지가 확인됐습니다. |
| B4 | 0/2 | UNVERIFIED | 이 MVID 실제 SceneManager reload→새 Awake→실제 재출발은 미실행입니다. |
| B5 | 2/2 | PASS | 현재 Departure failure and retry 전체 PASS로 잘못된 데이터/부분 생성 실패 rollback 및 재시도를 확인했습니다. |
| E1 | 2/2 | PASS | 원본 sampler/classifier standalone3041 검사의 생산 NdsEnclosureRules hash가 현재 ZIP과 동일합니다. 현재 NativeTouch458도 실제 raw pointer→sampler→actor 알림을 실행했습니다. |
| E2 | 2/2 | PASS | 동일 hash의 원본1004개 기하 벡터와 이번 실제 empty/success enclosure를 통과했습니다. 복수 대상 순서/선택 조건은 E3에서 구분합니다. |
| E3 | 2/2 | PASS | 현재 RopeAudit는 두 적격 대상의 nativeY순서 mark와 선택된 한 대상 grip까지 완료했습니다. NativeTouch458의 target35/neighbor16 및 empty-loop 알림도 PASS입니다. 후속 release/다른grip 전환 미완료는 E5/R8 해당 범위와 분리합니다. |
| E4 | 0/2 | UNVERIFIED | HP0 후보 제외/HP0 재마킹 및 입력 종료 전체 후반은 RopePlay/Integration 중단 뒤에 있어 이번에 완료되지 않았습니다. HP0 Hand 거부는 별도 H3입니다. |
| E5 | 2/2 | PASS | 현재 RopePlay 앞부분에서 release→표식유지→retouch, secondfinger, tool/grade 선택과 EquipmentInput의 전환을 완료했습니다. actor10 중 retouch/break 세부 복구는 R8로 분리합니다. |
| R1 | 2/2 | PASS | 동일 NdsRopeRules SHA256 318f4c29의 원본 DamageRate360 초기화 비교 증거를 유지합니다. 산술 helper와 실제 grip 연결을 분리합니다. |
| R2 | 2/2 | PASS | 동일 NdsRopeRules의 원본1800 Step 및1800 WorldDistance 비교로 Q12 누적 잔여 산술 증거를 유지합니다. 통합 로프 후반은 별도로 미검증입니다. |
| R3 | 0/2 | UNVERIFIED | 현재 실제40/80/160 및 소수거리 최대 reach 후반은 RopePlay252와 Audit438 중단 뒤에 있어 실행되지 않았습니다. |
| R4 | 0/2 | UNVERIFIED | 현재4FPS60tick wear/capacity는 일치하지만 실제 내구0→broken6→actor20 파단 후반을 실행하지 못했습니다. |
| R5 | 0/2 | UNVERIFIED | release 뒤에 있는 slack deficit+10/cap 전환 검사가 Hold161/Audit438 이후라 미실행입니다. 기다림entry reset이 slack회복 검사를 대신하지 않습니다. |
| R6 | 2/2 | PASS | 현재 RopePlay 실제 controller17→actor 한 tick의3px/world변위와 StrongHold 위치이동이 완료됐습니다.56gap/3px 산술 helper 및 실제 강한 이동을 연결했습니다. 미완료4FPS 소수frame/HP0 교차경계는 R10에 유지합니다. |
| R7 | 0/2 | UNVERIFIED | 현재 NativeBrace15013은6seed3600frame,70tick의brace53/extraWear53/해제후3px,실제 half-flee를 통과했습니다. 다만 강제이동의 invalidterrain 검사252가 visualtransform 비교로 실패하여 충돌 조건의 최종실행 증거는 닫히지 않았습니다. |
| R8 | 0/2 | UNVERIFIED | actual release18→waiting reset/carry보존→actor10(15tick/16번째전이) 앞부분은 PASS입니다. 그러나 actor10 재grip 관성을0으로 오해한 fixture가142에서 중단돼 break/HP0saved11/나머지 recovery 경로는 미검증입니다. |
| R9 | 0/2 | UNVERIFIED | 30/60/120/144FPS 고정손60tick HP68/rope710이 모두 native 기준과 일치합니다. 하지만 조건에 포함된 고정손 유지→내구파단 후반은 미실행이므로 전체2점을 부여하지 않습니다. |
| R10 | 0/2 | UNVERIFIED | 현재 HP0→READY actor논리는 통과하나 HP0 rope 명령수락·소모·파단 및4FPS/소수frame 전체 통합 후반은 미실행입니다. actor10의 기존 관성은 새17 강제이동과 분리해야 합니다. |
| H1 | 2/2 | PASS | 현재 NativeReactionOrder1696 및 NativeRefuge12836은 FSM→common→parent 순서, HP361 정수 회복 및 독 경계를 통과했습니다. |
| H2 | 2/2 | PASS | 현재 실제 actor8→10→11 READY, recovery50% 경계와 bombHP0 비READY를4FPS로 검증했습니다. Hand 입력 수집 성공과 구분합니다. |
| H3 | 2/2 | PASS | 현재 TouchCapture 전체 및 BombTimeline mixed 실제 raw Hand→postHand 수집1회/release중복없음이 PASS입니다. HP0비READY HAND33도300tick 상태를 바꾸지 않았습니다. |
| H4 | 0/2 | UNVERIFIED | Session의64선택/출발잠금은 PASS지만 실제 초과거부·정확히채움은 RopePlay342~352행 후반이어서 미실행입니다. |
| H5 | 2/2 | PASS | 현재 NativeSpecies 전체 PASS로142종 원본ID·메모리비용·profile 실제 Configure 연결을 확인했습니다. |
| M1 | 2/2 | PASS | 현재 NativeRoaming 전체와 NaturalRest가 PASS입니다. light 도착의 같은tick 새state update를 기대에 반영한 뒤 사회동물 추적/피로/포획전환/종료까지 완료됐습니다. |
| M2 | 2/2 | PASS | 현재 Refuge navigation/exterior 및 Hiding/return 전체 PASS로 위협/HP/표식 조건과3D 은신 입구를 확인했습니다. |
| M3 | 2/2 | PASS | 현재 NativeRefuge stage0..6이 threshold0/200/400/800/1600/2400/3200을 초과하는 첫 tick 복귀 및 pause를 통과했습니다. |
| M4 | 2/2 | PASS | 현재 NativeRefuge12836 및 HidingReturn에서 HP/독/시간 freeze, 잔여 tick 재개, carry, 선택셀 점유 대기와 visibility를 확인했습니다. |
| M5 | 2/2 | PASS | 현재 Animal avoidance 및 Refuge navigation/exterior, Hiding/return 전체를 통과했습니다. 확장바다/외부경로·동물/수면 blocker 회피 검사를 유지합니다. |
| G1 | 2/2 | PASS | 현재 Gun inventory/cadence/effects의 전체 PASS에12행 catalog/수치 검사가 포함됩니다. |
| G2 | 2/2 | PASS | 현재 GunContracts/Inventory가 공유31/6/61 재발사·마지막 탄약·빈 탄창 재시도 경계를 완료했습니다. |
| G3 | 2/2 | PASS | 현재 GunState/Inventory가 native class별 stop과60→30→120 재시작 및900cap을 통과했습니다. |
| G4 | 2/2 | PASS | 현재 NativeGunState의4FPS9/14/4/17/19, NativeTouch6/7, BombReaction1409의15 상태별 거부·만료·반복53과후속효과가 모두 PASS입니다. raw manager 입력 전달은 U5로 구분합니다. |
| G5 | 0/2 | UNVERIFIED | 중앙+6 scatter와 중복 처리는 현재 PASS이나 payload byte2와10개 visual slot의 원본 의미/수명/반환 근거는 여전히 미확정입니다. |
| G6 | 2/2 | PASS | 현재 GunInventory 전체에서 잘못된 aim/UI/pause/빈 탄창 및 READY gun 거부를 통과했습니다. raw 포인터 manager 전달 자체는 U5 별도입니다. |
| F1 | 2/2 | PASS | 현재 NativeFieldStates 전체 PASS로22종 catalog/기본 피해·반경·길이 원본 수치를 확인했습니다. |
| F2 | 2/2 | PASS | production PruneInactiveFoodActors로 비활성 meal을 bite 없이 정리했습니다. 현재 FoodAnimation/FieldEventBoundary/LureOwnership 및 Roaming light후반 전체 PASS로 소비/재접근/근접/지속성 경계를 완료했습니다. |
| F3 | 2/2 | PASS | 현재 FieldStates, BombReaction1409, BombTimeline323870이 PASS입니다. 후행 field방출t→actor수신t+1과 mixed316/317/324/325/340,common361 및 실제 trap/wire 반응을 확인했습니다. |
| F4 | 2/2 | PASS | 현재 BaitWire/WireGesture/DecoyGesture/FieldStates/BombTimeline 전체 PASS로 실제 preview·두번째touch·재고·취소·교체·원본pool반환/수명을 완료했습니다. |
| S1 | 1/1 | PASS | 동일 원본 clock helper 및 현재 Session clock 전체가 통과했습니다.72,066 비교는 명시60Hz/time-input 모델이며 NDS 실기59.826Hz 실측 일치라는 주장은 하지 않습니다. |
| S2 | 1/1 | PASS | 현재 Session calendar 검사는8일×4계절/연도 경계를 통과했습니다. 저장파일을 새씬에서 읽는 조건은 S5입니다. |
| S3 | 2/2 | PASS | 현재 Session clock/departure 검사는480게임분 및22시 제한과 귀환 시간을 통과했습니다. |
| S4 | 2/2 | PASS | 현재 Session transitions/Departure/Loadout 전체에서 준비·진행·종료·pause와 장비 잠금을 통과했습니다. fixture 공유등록 오염 후 입력 전달 문제는 별도 통합 조건에 기록합니다. |
| S5 | 0/2 | UNVERIFIED | 현재 archive/session PASS와 별개로 최신 실제 scene reload/save+backuphash 검사는 미실행입니다. |
| N1 | 1/1 | PASS | 현재 Seasonal/NativeSpecies 전체 PASS로128원본표/변환 JSON과 실제 BuildPlan 연결을 확인했습니다. |
| N2 | 1/1 | PASS | 현재4096 native 계획에서 추가 개체 제한/0x13 제외 등 원본 초기 생성 분기를 확인했습니다. |
| N3 | 1/1 | PASS | 현재 원본ID/ticket 가중치→142개 native profile 연결을 통과했습니다.15개 시각모델 대체를 규칙 동일성과 구분합니다. |
| N4 | 1/1 | PASS | 현재 map×season 및 출발 확정 날짜의 BuildPlan 검사를 통과했습니다. |
| N5 | 1/1 | PASS | 현재 Seasonal 실제 배치수/seeded 순서/간격 및 RopeAudit 실패 전 모든 초기spawn profile 검사까지 완료했습니다. |
| N6 | 1/1 | PASS | 현재 TouchCapture 및 mixed Bomb→Rope→Hand에서 기록1회,개체 비활성/등록삭제와 중복 없음이 완료됐습니다. 원본 초기 생성 호출과 일회spawner 구조로 즉시1:1대체 부재를 유지합니다. 장시간충원은 N7 미검증입니다. |
| N7 | 0/1 | UNVERIFIED | 원본 생성 direct call 및 manager198layout/594bounded frame 조사로 범위를 줄였으나 actor callback/다른 lifecycle/장시간 보충 여부는 전수 입증하지 못했습니다. |
| U1 | 1/1 | PASS | 현재 Loadout4667 및 실제 StartHunt→HUD 버튼에서 첫family·슬롯잠금·선택표시를 통과했습니다. |
| U2 | 1/1 | PASS | 현재 RopePlay 앞부분 실제pull cue/marker복구와 TouchCapture/BombMixed의 HP·READY/수집 표시를 완료했습니다. |
| U3 | 0/1 | UNVERIFIED | 실제 내구0/거리초과 파단 뒤 reason·0%·거리 HUD 검사가 로프 실패 뒤에 있어 미실행입니다. |
| U4 | 1/1 | PASS | 현재 Session 및 EquipmentInput137 전체 PASS로 시간·날짜·탄약/장비재고 표시를 모델과 확인했습니다.10차 고정사본을 사용합니다. |
| U5 | 0/1 | UNVERIFIED | 현재 raw pointer/HAND/UI/장비/secondfinger 상당수는 PASS지만 RopePlay의 실제 InputSystem mouse 전체후반(300행이후)이252실패로 미실행입니다. 전체 입력 ownership 조건은 유지합니다. |

## 실제 실패4건과 수정 요구

| 그룹 | 원인 분리 | 미실행 범위 | 조치 |
|---|---|---|---|
| Rope play integration | mechanical SurfacePosition과 visual transform의 높이/애니메이션을 혼합한 비교 가능성 | 252행 invalidterrain; 이후내구0/HP0/실제mouse/메모리용량 후반 미실행 | 반환false와 SurfacePosition/거리수치를 기록하고 전체 후반을 재실행합니다. |
| Native rope release, break and regrab recovery | 원본 stored recovery origin0과 현재 비영점 위치를 zero-inertia로 오해한 fixture | 142행 actor10 이동 기대; 이후break/saved11 후반 미실행 | 원본 Q12 관성단계와 실제좌표를 독립 대조하고 새17수락과 기존관성 이동을 구분합니다. |
| Stationary rope hold | waiting entry가 fractional carry까지0으로 만든다는 잘못된 기대 | 161행 release carry; 이후slack/pause/break 미실행 | waiting entrycarry보존/retouch초기화 원본을 따르고 뒤끝까지 검사합니다. |
| Rope integration audit | Release helper가 현재선택 RopeState를 읽어 null참조 | 438행 Release 후반; 이후grade/거리/파단/HP0/수집 후반 미실행 | 보존해야할 target.AttachedRope를 올바르게 관측하고 실제 state/HP/marker 불변검사를 유지합니다. |

## 다음 반복의 필수 증거

- **B4** 현재 완료할 소스로 실제 Restart→씬reload→Awake→재출발을 실행하고 save/backup hash 보존을 검증하십시오.
- **E4** HP0 후보/마킹/그리기종료/재그리기 실제 입력 후반을 재실행하십시오.
- **R3** 40/80/160/fractional 초과와 이동전 파단·다음 actor20 수신 경계를 다시 실행하십시오.
- **R4** capacity/remaining/zero→broken controller→다음 actor20를 검사하십시오.
- **R5** hold slack 회복과 transition-only/full-entry reset을 구분해 검사하십시오.
- **R7** 기존3600 RNG trace에 실제70tick wear/brace/절반 flee/해제후 이동까지 완주하십시오.
- **R8** 선택byte×60 waiting reset, retouch rate/carry 초기화, actor10 saved8/11·mark·입력거부·Q12관성·충돌을 실제 release18/break20 producer에서 검사하십시오.
- **R9** 30/60/120/144FPS 고정손 hold의 첫 warmup/산술tick/HP/wear 및 파단을 동일 tick 기준으로 비교하십시오.
- **R10** HP0 이후 실제 당김/내구/거리 파단의4FPS와 소수frame 경계를 재실행하십시오.
- **H4** 현재 native종 비용으로32/64/96 슬롯 잠금·정확히 채움·초과거부·중복수집을 다시 실행하십시오.
- **G5** payload byte2와10slot visual pool의 원본 getter/write/lifetime 경로를 추가 추적하고 생산 대응을 검증하십시오.
- **S5** 현재 MVID 실제 재로드에서0포획 저장/기존기록 유지/겨울경계/원본save+backuphash 보호를 검사하십시오.
- **N7** 원본 manager와 actor lifecycle의 간접 호출/활성슬롯 재사용을 추가 추적하기 전에는 상시충원 부재를 확정하지 마십시오.
- **U3** 실제 내구0 및 거리초과 파단 뒤 HUD 이유/거리/내구 표시를 확인하십시오.
- **U5** UI/viewport/무효좌표/secondfinger/toolchange에 각 controller phase가 중복입력을 소비하지 않는지 전체 입력테스트를 완주하십시오.

원본의 actor10 관성 이동과 rope17 강제이동을 구분해야 합니다. HP0 상태에서도 rope 산술은 이어질 수 있지만 실제 이동 수락은 actor상태에 따라 검증해야 합니다. 원본과 충돌하는 fixture 기대를 유지하거나 검증범위를 줄이지 않습니다.

세부 근거: `Hunting_Planner_Iteration_10_2026-11-26.json`, `Hunting_Planner_Iteration_10_Evidence_Index.json`, `QA_10_Execution_Reports`.
