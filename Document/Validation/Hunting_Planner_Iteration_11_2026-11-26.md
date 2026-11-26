# 기획자 독립 채점 — 반복11

**84/100 — PASS48 / FAIL0 / 미검증9. 팀장 최종 검토 대상이 아닙니다.**

실제32그룹30PASS/2FAIL, UTC 2026-11-26T07:06:25.3244199Z. Runtime `acad89b0-bc4a-48ef-b202-093b06faa3ab`, Editor `7530d764-d0bc-49a1-8dd2-d8f5b3acce99`.

11차 sourceZIP130개/PDB118개 일치와 QA_11_Execution_Reports를 확인했습니다. 고정57조건의 배점·검증범위는 유지하며 R8 원본 해석 정정 기록을 보존합니다.12차 수정과 아직 실행하지 않은 결과는 반영하지 않습니다.

완료된 fullAudit178·ReleaseRecovery92·논리좌표 충돌검사로 로프 회복/파단/표시 일부 점수를 복구했습니다. 남은 그룹실패를 숨기지 않으며, 독립검사로 완료된 부분과 실제로 실행되지 않은 후반을 분리했습니다.

## 분야별 점수

| 분야 | 점수 |
|---|---:|
| 빌드·씬·재시작 | 8/10 |
| 둘러싸기 입력 | 8/10 |
| 로프 계산·실제 적용 | 16/20 |
| HP·손·메모리 용량 | 8/10 |
| 이동·은신 | 10/10 |
| 총 | 10/12 |
| 필드 장비 | 8/8 |
| 세션·시간·저장 | 6/8 |
| 생성 규칙 | 6/7 |
| 입력·HUD | 4/5 |

## 고정57조건

| ID | 점수 | 상태 | 판단 |
|---|---:|---|---|
| B1 | 2/2 | PASS | 현재 Runtime acad89b0이 실제 실행됐으며 sourceZIP130개와 PDB118개 문서 체크섬이 일치합니다.10차와 runtime MVID는 같고 이번11차의 새 fixture 결과를 사용합니다. |
| B2 | 2/2 | PASS | Editor7530d764로32그룹30PASS/2FAIL을 실행했습니다.30/32 비율을 점수로 환산하지 않았습니다. |
| B3 | 2/2 | PASS | 실제 StartHunt/초기spawn profile이 정상이며 SessionValidation이 원본 Area의3개 controller참조를 보존/복원하도록 고쳤습니다. 현재 검사 전후 등록 유지가 확인됐습니다. |
| B4 | 0/2 | UNVERIFIED | 현재 완료된 runtime/editor로 실제 scene reload→새 Awake→재출발을 실행하지 않았습니다. |
| B5 | 2/2 | PASS | 현재 Departure failure and retry 전체 PASS로 잘못된 데이터/부분 생성 실패 rollback 및 재시도를 확인했습니다. |
| E1 | 2/2 | PASS | 원본 sampler/classifier standalone3041 검사의 생산 NdsEnclosureRules hash가 현재 ZIP과 동일합니다. 현재 NativeTouch458도 실제 raw pointer→sampler→actor 알림을 실행했습니다. |
| E2 | 2/2 | PASS | 동일 hash의 원본1004개 기하 벡터와 이번 실제 empty/success enclosure를 통과했습니다. 복수 대상 순서/선택 조건은 E3에서 구분합니다. |
| E3 | 2/2 | PASS | 현재 RopeAudit는 두 적격 대상의 nativeY순서 mark와 선택된 한 대상 grip까지 완료했습니다. NativeTouch458의 target35/neighbor16 및 empty-loop 알림도 PASS입니다. 후속 release/다른grip 전환 미완료는 E5/R8 해당 범위와 분리합니다. |
| E4 | 0/2 | UNVERIFIED | 현재 fullAudit178의 HP0 고갈/READY/Hand는 새 폐곡선의 HP0 후보 판정과 다릅니다. source11 Editor전체에서 HP0 개체를 새 loop로 둘러싼 후보 제외/기존mark/그리기종료 경계의 명시검사를 찾지 못했습니다. 근거 없이 이전 PASS를 상속하지 않습니다. |
| E5 | 2/2 | PASS | 현재 RopePlay 앞부분에서 release→표식유지→retouch, secondfinger, tool/grade 선택과 EquipmentInput의 전환을 완료했습니다. actor10 중 retouch/break 세부 복구는 R8로 분리합니다. |
| R1 | 2/2 | PASS | 동일 NdsRopeRules SHA256 318f4c29의 원본 DamageRate360 초기화 비교 증거를 유지합니다. 산술 helper와 실제 grip 연결을 분리합니다. |
| R2 | 2/2 | PASS | 동일 NdsRopeRules의 원본1800 Step 및1800 WorldDistance 비교로 Q12 누적 잔여 산술 증거를 유지합니다. 통합 로프 후반은 별도로 미검증입니다. |
| R3 | 2/2 | PASS | 동일 원본 산술 boundary 증거와 현재 fullAudit178에서 zoom/viewport 불변 reach, 정확한 최대 diagonal160,161초과 broken6→다음20,release18 우선 및 독립 mark 보존을 실제 확인했습니다. HP0 소수frame 교차행렬은 R10에 남깁니다. |
| R4 | 0/2 | UNVERIFIED | 현재 fullAudit의 실제292taut 내구0→20 파단은 PASS입니다. 그러나 RopePlay273의 grade불일치 rope가 피해없이 마모되어야 한다는 복합 assertion이 실패해 HP/bound/rate 값 원인이 아직 분리되지 않았습니다. grade별 실제 적용 전체는 미검증으로 유지합니다. |
| R5 | 2/2 | PASS | 현재 fullAudit와 Hold 실패 전 구간에서 controlled deficit25가 slack+10/tick으로 cap에 도달하고 HP불변·pause를 유지함을 확인했습니다. release waiting reset과 별도로 검증했습니다. |
| R6 | 2/2 | PASS | 현재 fullAudit의30/60/120/144FPS에서 pre-grip17 방출/동일frame actor소비를 실제4renderframe씩 확인했습니다. 실제3px/world 이동 및56gap 규칙 증거를 유지합니다. |
| R7 | 2/2 | PASS | 현재 NativeBrace15013의 RNG/extraWear/half-flee와 RopePlay의 invalidterrain 보완을 완료했습니다. 실제 moved=False 및 SurfacePosition 전후(34.85,0.72,-5.01) 일치를 기록해 visualtransform높이와 기계적충돌을 분리했습니다. |
| R8 | 2/2 | PASS | 현재 ReleaseRecovery92와 fullAudit178이 실제 release18/break20,waiting durability reset/carry보존/retouch초기화,actor8/10/saved11,무시입력,4FPS 파단순서와 독립Q12 관성좌표를 통과했습니다. Hold 마지막20 단언은 별도 fixture상태 확인이 필요하지만 동일 수신조건의 독립검사를 완료했습니다. |
| R9 | 2/2 | PASS | 현재 Hold의4FPS 고정손60tick HP68/rope710 일치와 fullAudit의 실제292회 고정taut 업데이트→durability0→다음20/mark해제/HP피해가 모두 완료됐습니다. 별도 Hold 최종단언 실패를 숨기지 않고 독립완료 증거로 판정합니다. |
| R10 | 0/2 | UNVERIFIED | fullAudit 단일HP0 state10의wear/17거부 및READY Hand는 PASS이나, 고정조건의HP0별4FPS·소수frame·이동수락·내구/거리파단 행렬은11차에 없습니다.12차 계획/새원본 state11 HP규칙 조사에 소급점수를 주지 않습니다. |
| H1 | 2/2 | PASS | 현재 NativeReactionOrder1696 및 NativeRefuge12836은 FSM→common→parent 순서, HP361 정수 회복 및 독 경계를 통과했습니다. |
| H2 | 2/2 | PASS | 현재 실제 actor8→10→11 READY, recovery50% 경계와 bombHP0 비READY를4FPS로 검증했습니다. Hand 입력 수집 성공과 구분합니다. |
| H3 | 2/2 | PASS | 현재 TouchCapture 전체 및 BombTimeline mixed 실제 raw Hand→postHand 수집1회/release중복없음이 PASS입니다. HP0비READY HAND33도300tick 상태를 바꾸지 않았습니다. |
| H4 | 0/2 | UNVERIFIED | 실제64선택/잠금은 통과했지만32/64/96 조건과 정확히채움/초과거부 후반은 RopePlay273 이후라 미실행입니다. |
| H5 | 2/2 | PASS | 현재 NativeSpecies 전체 PASS로142종 원본ID·메모리비용·profile 실제 Configure 연결을 확인했습니다. |
| M1 | 2/2 | PASS | 현재 Roaming전체 PASS를 유지합니다.9차238 실패의 정확한 원인은 새walk2/3 entry update와 다음tick arrival transition을 한tick에 기대한 fixture였습니다.10차에는entry/arrival을 분리하고RNG불변을 검사했습니다.19만료tick의새idle 피로+1은 별도 후속기대 정정입니다. |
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
| S5 | 0/2 | UNVERIFIED | 현재 단위 archive 검사는 통과했지만 실제 scene reload의 원본save/backuphash 보호와재출발은 미실행입니다. |
| N1 | 1/1 | PASS | 현재 Seasonal/NativeSpecies 전체 PASS로128원본표/변환 JSON과 실제 BuildPlan 연결을 확인했습니다. |
| N2 | 1/1 | PASS | 현재4096 native 계획에서 추가 개체 제한/0x13 제외 등 원본 초기 생성 분기를 확인했습니다. |
| N3 | 1/1 | PASS | 현재 원본ID/ticket 가중치→142개 native profile 연결을 통과했습니다.15개 시각모델 대체를 규칙 동일성과 구분합니다. |
| N4 | 1/1 | PASS | 현재 map×season 및 출발 확정 날짜의 BuildPlan 검사를 통과했습니다. |
| N5 | 1/1 | PASS | 현재 Seasonal 실제 배치수/seeded 순서/간격 및 RopeAudit 실패 전 모든 초기spawn profile 검사까지 완료했습니다. |
| N6 | 1/1 | PASS | 현재 TouchCapture 및 mixed Bomb→Rope→Hand에서 기록1회,개체 비활성/등록삭제와 중복 없음이 완료됐습니다. 원본 초기 생성 호출과 일회spawner 구조로 즉시1:1대체 부재를 유지합니다. 장시간충원은 N7 미검증입니다. |
| N7 | 0/1 | UNVERIFIED | 원본 생성 direct call 및 manager198layout/594bounded frame 조사로 범위를 줄였으나 actor callback/다른 lifecycle/장시간 보충 여부는 전수 입증하지 못했습니다. |
| U1 | 1/1 | PASS | 현재 Loadout4667 및 실제 StartHunt→HUD 버튼에서 첫family·슬롯잠금·선택표시를 통과했습니다. |
| U2 | 1/1 | PASS | 현재 RopePlay 앞부분 실제pull cue/marker복구와 TouchCapture/BombMixed의 HP·READY/수집 표시를 완료했습니다. |
| U3 | 1/1 | PASS | 현재 fullAudit178에서 durability0 cause0% HUD가 실제로 남고, maximum reach/Overstretched와 unrelatedmark보존을 확인했습니다. |
| U4 | 1/1 | PASS | 현재 Session 및 EquipmentInput137 전체 PASS로 시간·날짜·탄약/장비재고 표시를 모델과 확인했습니다.10차 고정사본을 사용합니다. |
| U5 | 0/1 | UNVERIFIED | RopePlay의 실제 InputSystem mouse구간300행이후는273행 실패로 미실행입니다. 현재 rawAPI/HAND/UI/secondfinger/gear PASS만으로 전체touch/mouse ownership을 대체하지 않습니다. |

## 남은9조건 — 프로그래머 전달

- **B4** 현재 완료할 소스로 실제 Restart→씬reload→Awake→재출발을 실행하고 save/backup hash 보존을 검증하십시오.
- **E4** 실제raw loop로 HP0 비READY 및READY/기존mark 개체의 후보 처리·마킹·그리기종료를 원본판정과 대조하십시오. HandHP0 거부와 섞지 마십시오.
- **R4** incompatible-wire 실패에서Bound/HP/maxHP/rate/remaining/phase/currentactorstate를 분리기록하고 원본zero-rate/grade와 실제292tick파단을 모두 재검사하십시오.
- **R10** 원본 state10/11의17수락·HP동작을 확정한 뒤 HP0→READY 전후의4FPS/소수frame/내구마모/거리파단·marker 경계를 복원하십시오.
- **H4** 현재 native종 비용으로32/64/96 슬롯 잠금·정확히 채움·초과거부·중복수집을 다시 실행하십시오.
- **G5** payload byte2와10slot visual pool의 원본 getter/write/lifetime 경로를 추가 추적하고 생산 대응을 검증하십시오.
- **S5** 현재 MVID 실제 재로드에서0포획 저장/기존기록 유지/겨울경계/원본save+backuphash 보호를 검사하십시오.
- **N7** 원본 manager와 actor lifecycle의 간접 호출/활성슬롯 재사용을 추가 추적하기 전에는 상시충원 부재를 확정하지 마십시오.
- **U5** UI/viewport/무효좌표/secondfinger/toolchange에 각 controller phase가 중복입력을 소비하지 않는지 전체 입력테스트를 완주하십시오.

## 실제 실패2건

| 그룹 | 분류 | 중단/검증범위 | 조치 |
|---|---|---|---|
| Rope play integration | grade불일치 rope의복합assertion 실패, 원인분리중 | 273행:bound/HP/rate 중 무엇이 원본기대와 다른지 별도기록이 없음. 이후실제mouse·capacity·바다HP후반 미실행. | 각값과actorstate/제어phase를기록하고고정원본요구를유지해뒤끝까지재실행합니다. |
| Stationary rope hold | actor20 수신 전 fixture상태/명령순서 진단필요 | 215행:state8의20수신→mark해제 기대 실패. 독립ReleaseRecovery의실제8→20및10→20무시와fullAudit파단은완료됨. | 수신직전state/event순서를확인하고10/6에서20을무시하는원본과8에서수락하는원본을구분합니다. |

9차 light 실패설명 보충: 새walk2/3 entry update와 다음tick의arrival transition을 한tick에 기대한 fixture였습니다.19 entry의counter가1감산된 문제로 단정하면 안 됩니다.19만료의새idle피로+1은 별도기대수정입니다.

세부 근거: `Hunting_Planner_Iteration_11_2026-11-26.json`, `Hunting_Planner_Iteration_11_Evidence_Index.json`, `QA_11_Execution_Reports`.
