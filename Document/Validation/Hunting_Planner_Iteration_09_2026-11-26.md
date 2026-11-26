# 기획자 독립 채점 — 반복9

**52/100 — PASS30 / FAIL1 / 미검증26. 팀장 최종 검토 대상이 아닙니다.**

실제 Unity:32그룹19PASS/13FAIL, 2026-11-26T06:40:04.3931522Z. Runtime `92066113-1bc6-4c92-b132-2c2533b8a74c`, Editor `b730e636-1f67-4ec8-a82f-92afd945fa6c`.

배점·검증범위는 유지하며 R8의 잘못된 원본 추정은 full-entry 근거로 정정한 기록을 보존합니다. 9차 ZIP130개 해시와 PDB118개가 일치합니다. 이후10차 수정/결과는 반영하지 않았습니다.

## 검증 회귀의 의미

SessionValidation의 임시 Capture가 공유 Area 등록을 지운 뒤 원본 로프·Hand·필드 controller를 복원하지 않아 많은 실제 입력 검사가 시작부터 중단됐습니다. 정상 단일Capture 초기화 결함으로 일반화하지 않지만, 중단된 후반을 기존 PASS로 대체할 수는 없습니다. 점수 하락은 테스트 그룹 비율 환산이 아니라 현재 구현의 검증 공백을 반영합니다.

확인된 생산 결함은 F2의 비활성 동물 식사 참조 정리 누락입니다. 원본 산술·기하의 동일 source hash 증거와 현재 완료된 상태/은신 검사는 각 조건에 한해 인정합니다. 이전 EquipmentInput PASS137 보고는 현재 FAIL 결과보다 오래된 것으로 제외합니다.

## 분야별 점수

| 분야 | 점수 |
|---|---:|
| 빌드·씬·재시작 | 8/10 |
| 둘러싸기 입력 | 4/10 |
| 로프 계산·실제 적용 | 4/20 |
| HP·손·메모리 용량 | 6/10 |
| 이동·은신 | 8/10 |
| 총 | 8/12 |
| 필드 장비 | 2/8 |
| 세션·시간·저장 | 6/8 |
| 생성 규칙 | 5/7 |
| 입력·HUD | 1/5 |

## 고정57조건 판정

| ID | 배점 | 상태 | 판단 |
|---|---:|---|---|
| B1 | 2/2 | PASS | 현재 Runtime 92066113이 실제 Unity에 로드되어 실행됐습니다. ZIP130개 SHA256 및 PDB118개 문서 체크섬과 일치합니다. |
| B2 | 2/2 | PASS | 현재 Editor b730e636으로 32개 통합 그룹을 실행했습니다. 13개 기능 실패는 해당 조건에서 별도로 판정합니다. |
| B3 | 2/2 | PASS | 실제 StartHunt와 초기 runtime population/profile 검사가 완료됐습니다. 이후 SessionValidation의 임시 Capture 삭제가 공유 Area 등록을 지운 fixture 오염은 정상 단일 Capture 초기화 자체의 누락 증거와 구분합니다. |
| B4 | 0/2 | UNVERIFIED | 현재 MVID로 실제 SceneManager reload→새 Awake→실제 재출발을 실행하지 않았습니다. 이전3차 reload를 재사용하지 않습니다. |
| B5 | 2/2 | PASS | 현재 Departure failure and retry 전체 PASS로 잘못된 데이터/부분 생성 실패 rollback 및 재시도를 확인했습니다. |
| E1 | 2/2 | PASS | 원본 sampler/classifier standalone3041 검사의 생산 NdsEnclosureRules hash가 현재 ZIP과 동일합니다. 현재 NativeTouch458도 실제 raw pointer→sampler→actor 알림을 실행했습니다. |
| E2 | 2/2 | PASS | 동일 hash의 원본1004개 기하 벡터와 이번 실제 empty/success enclosure를 통과했습니다. 복수 대상 순서/선택 조건은 E3에서 구분합니다. |
| E3 | 0/2 | UNVERIFIED | NativeTouch458은 성공 target35/neighbor16 및 빈 루프를 통과했습니다. 그러나 복수 적격 대상 Y순서와 단일 grip 전환을 검사하는 RopeAudit가 첫 marking에서 중단되어 전체 조건은 닫히지 않았습니다. |
| E4 | 0/2 | UNVERIFIED | 실제 일반 HP0 후보 제외/재마킹 및 그리기 종료 후반에 도달하지 못했습니다. NativeReactionOrder의 READY 논리 검사만으로 입력 후보 처리 전체를 대신하지 않습니다. |
| E5 | 0/2 | UNVERIFIED | 새 controller phase에서 놓기/retouch/tool switching 실제 통합 검사가 첫 enclosure 단계에서 중단됐습니다. |
| R1 | 2/2 | PASS | 동일 NdsRopeRules SHA256 318f4c29의 원본 DamageRate360 초기화 비교 증거를 유지합니다. 산술 helper와 실제 grip 연결을 분리합니다. |
| R2 | 2/2 | PASS | 동일 NdsRopeRules의 원본1800 Step 및1800 WorldDistance 비교로 Q12 누적 잔여 산술 증거를 유지합니다. 통합 로프 후반은 별도로 미검증입니다. |
| R3 | 0/2 | UNVERIFIED | 새 controller 연결에서 거리40/80/160 및 fractional overstretch 실제 후반까지 실행되지 않았습니다. |
| R4 | 0/2 | UNVERIFIED | 기본 grade 산술은 있으나 실제 capacity 전환/내구0→파단 이벤트 연결이 시작 grip 실패로 중단됐습니다. |
| R5 | 0/2 | UNVERIFIED | 실제 느슨한 줄 회복/용량 전환 구간이 현재 MVID에서 실행되지 않았습니다. |
| R6 | 0/2 | UNVERIFIED | 실제 강한 grip17의56-gap/3-pixel 이동 후반이 중단됐습니다. NativeTouch의 state7 반발 이동은 별도 동작입니다. |
| R7 | 0/2 | UNVERIFIED | seed6개×600frame의 brace RNG는 완료했고 NativeTouch의 재mark 보존/추가wear도 통과했습니다. 그러나 실제70tick grip 및 half-flee 연계 검사는 최초 mark 실패로 중단됐습니다. |
| R8 | 0/2 | UNVERIFIED | source9에 원본 full-entry reset 및 actor10/recoil 구현이 있으나 실제 release/regrab fixture는 첫 enclosure에서 중단됐습니다. helper 원본 비교만으로 전체 release 경로를 합격시키지 않습니다. 기존 원본 추정 오류 정정과2점 범위는 유지합니다. |
| R9 | 0/2 | UNVERIFIED | StationaryHold는30FPS 최초 grip 구성부터 실패했습니다. 현재4FPS 고정손 좌표 HP/wear/break 실행 증거가 없습니다. |
| R10 | 0/2 | UNVERIFIED | HP0 held pull 및 내구/거리 파단4FPS 후반에 도달하지 못했습니다. |
| H1 | 2/2 | PASS | 현재 NativeReactionOrder1696 및 NativeRefuge12836은 FSM→common→parent 순서, HP361 정수 회복 및 독 경계를 통과했습니다. |
| H2 | 2/2 | PASS | 현재 실제 actor8→10→11 READY, recovery50% 경계와 bombHP0 비READY를4FPS로 검증했습니다. Hand 입력 수집 성공과 구분합니다. |
| H3 | 0/2 | UNVERIFIED | TouchCapture는 HAND33의 post-native 입력 처리에서 실패했고 RopeAudit/BombTimeline의 실제 Hand 수집 후반도 중단됐습니다. 직접 Target.Collect는 입력 중복 검사나 수집기 기록을 대신하지 않습니다. |
| H4 | 0/2 | UNVERIFIED | 32/64/96 용량 선택의 정적 코드가 남아 있어도 현재 실제 초과거부/정확히 채움/중복방지 audit 후반은 실행되지 않았습니다. |
| H5 | 2/2 | PASS | 현재 NativeSpecies 전체 PASS로142종 원본ID·메모리비용·profile 실제 Configure 연결을 확인했습니다. |
| M1 | 0/2 | UNVERIFIED | 일반/빠른 이동·피로·Tick0/Area4FPS 앞부분은 완료했으나 light 도착238행에서 중단되어 뒤의 사회행동/추적 모드까지 재실행하지 못했습니다. 원본과 fixture 기대 차이는 미확정으로 남깁니다. |
| M2 | 2/2 | PASS | 현재 Refuge navigation/exterior 및 Hiding/return 전체 PASS로 위협/HP/표식 조건과3D 은신 입구를 확인했습니다. |
| M3 | 2/2 | PASS | 현재 NativeRefuge stage0..6이 threshold0/200/400/800/1600/2400/3200을 초과하는 첫 tick 복귀 및 pause를 통과했습니다. |
| M4 | 2/2 | PASS | 현재 NativeRefuge12836 및 HidingReturn에서 HP/독/시간 freeze, 잔여 tick 재개, carry, 선택셀 점유 대기와 visibility를 확인했습니다. |
| M5 | 2/2 | PASS | 현재 Animal avoidance 및 Refuge navigation/exterior, Hiding/return 전체를 통과했습니다. 확장바다/외부경로·동물/수면 blocker 회피 검사를 유지합니다. |
| G1 | 2/2 | PASS | 현재 Gun inventory/cadence/effects의 전체 PASS에12행 catalog/수치 검사가 포함됩니다. |
| G2 | 2/2 | PASS | 현재 GunContracts/Inventory가 공유31/6/61 재발사·마지막 탄약·빈 탄창 재시도 경계를 완료했습니다. |
| G3 | 2/2 | PASS | 현재 GunState/Inventory가 native class별 stop과60→30→120 재시작 및900cap을 통과했습니다. |
| G4 | 0/2 | UNVERIFIED | 새4FPS state9/14/4/17/19와 NativeTouch6/7은 PASS입니다. 그러나 별도 실제 bomb15 진입 후 gun 거부/만료 검사가 controller 첫 출력 미수신으로 중단돼 현재 전체 상태 연계는 미검증입니다. |
| G5 | 0/2 | UNVERIFIED | 중앙+6 scatter와 중복 처리는 현재 PASS이나 payload byte2와10개 visual slot의 원본 의미/수명/반환 근거는 여전히 미확정입니다. |
| G6 | 2/2 | PASS | 현재 GunInventory 전체에서 잘못된 aim/UI/pause/빈 탄창 및 READY gun 거부를 통과했습니다. raw 포인터 manager 전달 자체는 U5 별도입니다. |
| F1 | 2/2 | PASS | 현재 NativeFieldStates 전체 PASS로22종 catalog/기본 피해·반경·길이 원본 수치를 확인했습니다. |
| F2 | 0/2 | FAIL | FoodAnimation128행에서 disabled actor meal 제거가 실제 실패했습니다. source9가 Area 등록 개체만 순회하면서 OnDisable로 빠진 개체의 meal을 정리하지 못합니다. light 후반도 Roaming238에서 미완료입니다. |
| F3 | 0/2 | UNVERIFIED | NativeFieldStates는 PASS지만 새 후행 controller→다음 actor 수신의 BombTimeline/Reaction이 첫 scenario에서 실패하여 bomb/혼합/재발동 전체 실제 경로를 확인하지 못했습니다. |
| F4 | 0/2 | UNVERIFIED | 현재 Bait/Wire 직접 API 검사는 PASS입니다. 실제 Wire/Decoy raw gesture는 첫 preview 생성에서, Bomb pool은 첫 scenario에서 중단되어 배치/교체/재고/전체 수명 통합 조건은 미검증입니다. |
| S1 | 1/1 | PASS | 동일 원본 clock helper 및 현재 Session clock 전체가 통과했습니다.72,066 비교는 명시60Hz/time-input 모델이며 NDS 실기59.826Hz 실측 일치라는 주장은 하지 않습니다. |
| S2 | 1/1 | PASS | 현재 Session calendar 검사는8일×4계절/연도 경계를 통과했습니다. 저장파일을 새씬에서 읽는 조건은 S5입니다. |
| S3 | 2/2 | PASS | 현재 Session clock/departure 검사는480게임분 및22시 제한과 귀환 시간을 통과했습니다. |
| S4 | 2/2 | PASS | 현재 Session transitions/Departure/Loadout 전체에서 준비·진행·종료·pause와 장비 잠금을 통과했습니다. fixture 공유등록 오염 후 입력 전달 문제는 별도 통합 조건에 기록합니다. |
| S5 | 0/2 | UNVERIFIED | 현재 archive/session 단위 PASS는 있지만 이 MVID의 실제 씬재로드와 원본save/backup 보호 검사는 실행하지 않았습니다. |
| N1 | 1/1 | PASS | 현재 Seasonal/NativeSpecies 전체 PASS로128원본표/변환 JSON과 실제 BuildPlan 연결을 확인했습니다. |
| N2 | 1/1 | PASS | 현재4096 native 계획에서 추가 개체 제한/0x13 제외 등 원본 초기 생성 분기를 확인했습니다. |
| N3 | 1/1 | PASS | 현재 원본ID/ticket 가중치→142개 native profile 연결을 통과했습니다.15개 시각모델 대체를 규칙 동일성과 구분합니다. |
| N4 | 1/1 | PASS | 현재 map×season 및 출발 확정 날짜의 BuildPlan 검사를 통과했습니다. |
| N5 | 1/1 | PASS | 현재 Seasonal 실제 배치수/seeded 순서/간격 및 RopeAudit 실패 전 모든 초기spawn profile 검사까지 완료했습니다. |
| N6 | 0/1 | UNVERIFIED | 현재 실제 Hand 수집→목록 기록→개체 제거→즉시1:1 재생성 없음의 종합 후반이 중단됐습니다. 직접 Target.Collect만으로 수집 목록 기록까지 확인했다고 하지 않습니다. |
| N7 | 0/1 | UNVERIFIED | 원본 생성 direct call 및 manager198layout/594bounded frame 조사로 범위를 줄였으나 actor callback/다른 lifecycle/장시간 보충 여부는 전수 입증하지 못했습니다. |
| U1 | 1/1 | PASS | 현재 Loadout4667 및 실제 StartHunt→HUD 버튼에서 첫family·슬롯잠금·선택표시를 통과했습니다. |
| U2 | 0/1 | UNVERIFIED | 현재 mark/HP 일부는 NativeTouch에서 확인했으나 실제 pull→READY→Hand 완료 표시 후반이 중단됐습니다. |
| U3 | 0/1 | UNVERIFIED | 현재 durability0/최대거리 break 이유와 rope HUD 통합 후반이 실행되지 않았습니다. |
| U4 | 0/1 | UNVERIFIED | Session 시간/날짜 표시는 PASS지만 EquipmentInput은 실제 food배치 시 실패하여 장비 소비 후 재고 표시까지 이번 실행에서 완료하지 못했습니다. 이전 PASS137 txt는 stale로 제외합니다. |
| U5 | 0/1 | UNVERIFIED | NativeTouch의 raw pointer 일부와 GunInventory의 UI경계는 통과했습니다. 그러나 전체 mouse/touch ownership 및 tool별 native phase 전달 후반은 Rope/Equipment/Decoy/Wire 실패로 미완료입니다. |

## 프로그래머 전달 사항

- **B4** 현재 완료할 소스로 실제 Restart→씬reload→Awake→재출발을 실행하고 save/backup hash 보존을 검증하십시오.
- **E3** 등록 복구 후 복수 적격 대상 nativeY순서, target35/neighbor16, 하나의active grip 및 target전환을 모두 검사하십시오.
- **E4** HP0 후보/마킹/그리기종료/재그리기 실제 입력 후반을 재실행하십시오.
- **E5** release·retouch·secondfinger·tool change를 새 native phase마다 검사하십시오.
- **R3** 40/80/160/fractional 초과와 이동전 파단·다음 actor20 수신 경계를 다시 실행하십시오.
- **R4** capacity/remaining/zero→broken controller→다음 actor20를 검사하십시오.
- **R5** hold slack 회복과 transition-only/full-entry reset을 구분해 검사하십시오.
- **R6** controller17 출력과 다음 actor의56-gap/3px 이동 및 충돌 처리를4FPS로 검사하십시오.
- **R7** 기존3600 RNG trace에 실제70tick wear/brace/절반 flee/해제후 이동까지 완주하십시오.
- **R8** 선택byte×60 waiting reset, retouch rate/carry 초기화, actor10 saved8/11·mark·입력거부·Q12관성·충돌을 실제 release18/break20 producer에서 검사하십시오.
- **R9** 30/60/120/144FPS 고정손 hold의 첫 warmup/산술tick/HP/wear 및 파단을 동일 tick 기준으로 비교하십시오.
- **R10** HP0 이후 실제 당김/내구/거리 파단의4FPS와 소수frame 경계를 재실행하십시오.
- **H3** HAND33 비READY 무변경과 READY22 누름시1회수집/drag·release 중복없음을 실제 입력 phase로 검사하십시오.
- **H4** 현재 native종 비용으로32/64/96 슬롯 잠금·정확히 채움·초과거부·중복수집을 다시 실행하십시오.
- **M1** light 도착 native entry/update 기대를 원본에 맞춰 구분하고, 뒷부분 사회동물 추적/종료/포획전환까지 재실행하십시오.
- **G4** controller출력→다음actor수신으로 bomb15를 구성해 gun거부/expiry/후속status를 실제 입력으로 검증하고 기존4FPS 행렬을 유지하십시오.
- **G5** payload byte2와10slot visual pool의 원본 getter/write/lifetime 경로를 추가 추적하고 생산 대응을 검증하십시오.
- **F2** OnDisable/제거된 eater의 stale meal을 정리하되 bite/fullness/fatigue가 추가되지 않게 하고 재활성화/재섭식·light 후반도 검사하십시오.
- **F3** 후행 field controller native tick t 방출→actor t+1 수신, 혼합 Bomb→Rope→Hand340 및 common361 경계를 전체29시나리오/4FPS로 완주하십시오.
- **F4** 실제 raw Wire/Decoy preview→두번째touch→재고소비·취소·교체와 Bomb/Mine pool반환까지 완주하십시오.
- **S5** 현재 MVID 실제 재로드에서0포획 저장/기존기록 유지/겨울경계/원본save+backuphash 보호를 검사하십시오.
- **N6** 실제 Hand collection의 기록/등록삭제/다음 simulation tick 개체수를 확인하십시오.
- **N7** 원본 manager와 actor lifecycle의 간접 호출/활성슬롯 재사용을 추가 추적하기 전에는 상시충원 부재를 확정하지 마십시오.
- **U2** 실제 raw capture 전체 성공 경로에서 mark/HP/pull/READY HUD 표시를 확인하십시오.
- **U3** 실제 내구0 및 거리초과 파단 뒤 HUD 이유/거리/내구 표시를 확인하십시오.
- **U4** 현재 장비배치 성공/실패 후 재고·탄약·날짜·시간 HUD를 같은 model과 대조하십시오.
- **U5** UI/viewport/무효좌표/secondfinger/toolchange에 각 controller phase가 중복입력을 소비하지 않는지 전체 입력테스트를 완주하십시오.

## 실제 실패13건

| 그룹 | 분류 | 중단 조건 |
|---|---|---|
| Native free roaming and fatigue | light entry/update 기대와 생산 원인 분리 필요; 사회행동 후반 미실행 | System.InvalidOperationException: [Roaming validation] Light walk/fast arrival state differs |
| Native bomb event timeline and pool return | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: scenario=0 fps=30 render=1 native=2: The shared controller counter matches original ARM state. |
| Native bomb reaction and gun rejection | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: class=1 fps=30: Actual event53 enters free state15 and cancels the sole fixture hold. |
| Native food animation and portion consumption | 생산 식사 참조 정리 누락 확인; F2 FAIL | System.InvalidOperationException: Food animation: disabled actor cancels meal without bite |
| Wire replacement gesture and inventory | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: Wire 0: first tap begins preview without placing or spending |
| Decoy second-touch gesture and inventory | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: First touchdown creates direction preview without spending stock | preview=False placed=0 stock=5 lastPlacement= |
| Touch capture | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: [Capture validation] NonREADY HAND33 changed logical rest/flee instead of presentation alone. |
| Rope play integration | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: Circle release marks the target and ends the first gesture |
| Native rope release, break and regrab recovery | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: release18 and waiting1 entry: Actual enclosure reaches marked actor8 [state=1, timer=0, saved=8, HP=1000, mark=False] |
| Stationary rope hold | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: 30 FPS: enclosure and retouch start a grip |
| Native random brace and extra rope wear | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: [Native brace] Circle should create actual rope mark |
| Rope integration audit | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.Exception: One enclosure marks both geometrically eligible actors with ascending native Y slots |
| Equipment input and HUD | 공유 Area 등록이 사라진 fixture 오염/phase 실행 차단; 실제 후반 미검증 | System.InvalidOperationException: Tapping land places one food and spends its own stock |

실제 새 씬 재로드와 live smoke는 아직 실행되지 않았습니다. G5 payload/visual pool과 N7 장시간 보충스폰 원본 근거도 미확정으로 유지합니다.

세부 근거: `Hunting_Planner_Iteration_09_2026-11-26.json`, `Hunting_Planner_Iteration_09_Evidence_Index.json`, `Hunting_Iteration9_Source_Snapshot.zip`.
