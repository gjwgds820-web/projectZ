# 기획자 독립 채점 — 반복13

**90/100 — PASS51 / FAIL0 / 미검증6. 팀장 최종 검토 대상이 아닙니다.**

실제32그룹31PASS/1FAIL, UTC 2026-11-26T07:14:50.9554721Z. Runtime `e1cc8981-611b-461c-86dc-1fb9d37c16ee`, Editor `fbf10d63-935b-4484-87d3-68035bd3cf1a`.

13차ZIP130개 source와PDB118개 체크섬을 확인했습니다.12차는Editor컴파일 실패로Unity를실행하지않았으며별도점수를부여하지않습니다.14차변경은반영하지않습니다.

새HP0행렬은4FPS의recovery10/READY11·내구마모·최종내구1·최대거리파단·그리기종료·실제Hand수집을완료했습니다.원본READY11의17수신시HP1감소선행도12개원본벡터와현재생산코드로검증했습니다.

## 분야별 점수

| 분야 | 점수 |
|---|---:|
| 빌드·씬·재시작 | 8/10 |
| 둘러싸기 입력 | 10/10 |
| 로프 계산·실제 적용 | 20/20 |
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
| B1 | 2/2 | PASS | Runtime e1cc8981을 실제Unity에서 실행했습니다.13차ZIP130개 source hash와PDB118문서 체크섬이 일치합니다.12차Editor 컴파일 실패 결과를 이번 성공으로 덮어쓰지 않았습니다. |
| B2 | 2/2 | PASS | Editor fbf10d63으로32그룹31PASS/1FAIL을 실행했습니다.12차는컴파일 실패로미실행·무채점이며 별도기록을 보존했습니다. |
| B3 | 2/2 | PASS | 실제 StartHunt/초기spawn profile이 정상이며 SessionValidation이 원본 Area의3개 controller참조를 보존/복원하도록 고쳤습니다. 현재 검사 전후 등록 유지가 확인됐습니다. |
| B4 | 0/2 | UNVERIFIED | 현재13차MVID로 실제 scene reload→새Awake→실제재출발은 미실행입니다. |
| B5 | 2/2 | PASS | 현재 Departure failure and retry 전체 PASS로 잘못된 데이터/부분 생성 실패 rollback 및 재시도를 확인했습니다. |
| E1 | 2/2 | PASS | 원본 sampler/classifier standalone3041 검사의 생산 NdsEnclosureRules hash가 현재 ZIP과 동일합니다. 현재 NativeTouch458도 실제 raw pointer→sampler→actor 알림을 실행했습니다. |
| E2 | 2/2 | PASS | 동일 hash의 원본1004개 기하 벡터와 이번 실제 empty/success enclosure를 통과했습니다. 복수 대상 순서/선택 조건은 E3에서 구분합니다. |
| E3 | 2/2 | PASS | 현재 RopeAudit는 두 적격 대상의 nativeY순서 mark와 선택된 한 대상 grip까지 완료했습니다. NativeTouch458의 target35/neighbor16 및 empty-loop 알림도 PASS입니다. 후속 release/다른grip 전환 미완료는 E5/R8 해당 범위와 분리합니다. |
| E4 | 2/2 | PASS | 현재4FPS HP0 READY11 raw폐곡선은 기하후보 포함→35queued→기존mark/READY 보존·sample/visible stroke종료까지 PASS입니다. BombMixed도HP0 비READY·unmarked에서새폐곡선315→방출316→mark317→8/10/11을 실제통과하여 신규mark경로를 보완합니다. HP0를기하후보에서일괄제외해야한다는 이전설명은잘못됐습니다. |
| E5 | 2/2 | PASS | 현재 RopePlay 앞부분에서 release→표식유지→retouch, secondfinger, tool/grade 선택과 EquipmentInput의 전환을 완료했습니다. actor10 중 retouch/break 세부 복구는 R8로 분리합니다. |
| R1 | 2/2 | PASS | 동일 NdsRopeRules SHA256 318f4c29의 원본 DamageRate360 초기화 비교 증거를 유지합니다. 산술 helper와 실제 grip 연결을 분리합니다. |
| R2 | 2/2 | PASS | 동일 NdsRopeRules의 원본1800 Step 및1800 WorldDistance 비교로 Q12 누적 잔여 산술 증거를 유지합니다. 통합 로프 후반은 별도로 미검증입니다. |
| R3 | 2/2 | PASS | 동일 원본 산술 boundary 증거와 현재 fullAudit178에서 zoom/viewport 불변 reach, 정확한 최대 diagonal160,161초과 broken6→다음20,release18 우선 및 독립 mark 보존을 실제 확인했습니다. HP0 소수frame 교차행렬은 R10에 남깁니다. |
| R4 | 2/2 | PASS | 현재12grade maximum원본산술(동일NdsRopeRules hash),fullAudit371의실제292taut 내구0/용량→broken6→20 및Hold62의capacity/remaining 비교가완료됐습니다. 남은RopePlay실패는산술전boundFalse/pullingFalse/rateNull의fixture구성실패로분리되어이조건의완료증거를반박하지않습니다. zero-rate장시간시나리오자체를완주했다고주장하지는않습니다. |
| R5 | 2/2 | PASS | 현재 fullAudit와 Hold 실패 전 구간에서 controlled deficit25가 slack+10/tick으로 cap에 도달하고 HP불변·pause를 유지함을 확인했습니다. release waiting reset과 별도로 검증했습니다. |
| R6 | 2/2 | PASS | 현재 fullAudit의30/60/120/144FPS에서 pre-grip17 방출/동일frame actor소비를 실제4renderframe씩 확인했습니다. 실제3px/world 이동 및56gap 규칙 증거를 유지합니다. |
| R7 | 2/2 | PASS | 현재 NativeBrace15013의 RNG/extraWear/half-flee와 RopePlay의 invalidterrain 보완을 완료했습니다. 실제 moved=False 및 SurfacePosition 전후(34.85,0.72,-5.01) 일치를 기록해 visualtransform높이와 기계적충돌을 분리했습니다. |
| R8 | 2/2 | PASS | 현재ReleaseRecovery와fullAudit371/Hold62가release18/break20의8·10·11별수신,waiting durabilityreset/carry보존,retouch초기화,Q12관성,4FPS를완료했습니다. 원본추정오류정정기록은유지합니다. |
| R9 | 2/2 | PASS | 현재 Hold의4FPS 고정손60tick HP68/rope710 일치와 fullAudit의 실제292회 고정taut 업데이트→durability0→다음20/mark해제/HP피해가 모두 완료됐습니다. 별도 Hold 최종단언 실패를 숨기지 않고 독립완료 증거로 판정합니다. |
| R10 | 2/2 | PASS | 현재fullAudit371의새4FPS행렬이HP0 recovery10의17거부/기존관성·READY11의3px허용·양수잔여내구마모·소수renderframe불변·마지막내구1및최대거리파단을완료했습니다. actor11은20을무시해mark와READY가남고waiting reset100%HUD를보이며이후Hand1회수집합니다. 별도원본12벡터에서17의HP1감소가회복threshold보다먼저인점도실제생산교정·검증됐습니다. |
| H1 | 2/2 | PASS | 현재 NativeReactionOrder1696 및 NativeRefuge12836은 FSM→common→parent 순서, HP361 정수 회복 및 독 경계를 통과했습니다. |
| H2 | 2/2 | PASS | 현재ReactionOrder와NativeGunState 원본12벡터를통해8→10→11,기본회복threshold와READY11event17의HP1감소선행을확인했습니다. max1000/HP500에서17은499로남고501에서는500이되어READY를종료합니다.이새경계를과거11차검사에소급하지않습니다. |
| H3 | 2/2 | PASS | 현재 TouchCapture 전체 및 BombTimeline mixed 실제 raw Hand→postHand 수집1회/release중복없음이 PASS입니다. HP0비READY HAND33도300tick 상태를 바꾸지 않았습니다. |
| H4 | 0/2 | UNVERIFIED | Session의64선택/잠금은통과했지만실제초과거부·정확히채움은RopePlay273이후후반이므로현재도미실행입니다. |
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
| S5 | 0/2 | UNVERIFIED | 현재archive/session 단위검사는PASS이나실제scene reload/save+backuphash보호·재출발은아직실행하지않았습니다. |
| N1 | 1/1 | PASS | 현재 Seasonal/NativeSpecies 전체 PASS로128원본표/변환 JSON과 실제 BuildPlan 연결을 확인했습니다. |
| N2 | 1/1 | PASS | 현재4096 native 계획에서 추가 개체 제한/0x13 제외 등 원본 초기 생성 분기를 확인했습니다. |
| N3 | 1/1 | PASS | 현재 원본ID/ticket 가중치→142개 native profile 연결을 통과했습니다.15개 시각모델 대체를 규칙 동일성과 구분합니다. |
| N4 | 1/1 | PASS | 현재 map×season 및 출발 확정 날짜의 BuildPlan 검사를 통과했습니다. |
| N5 | 1/1 | PASS | 현재 Seasonal 실제 배치수/seeded 순서/간격 및 RopeAudit 실패 전 모든 초기spawn profile 검사까지 완료했습니다. |
| N6 | 1/1 | PASS | 현재 TouchCapture 및 mixed Bomb→Rope→Hand에서 기록1회,개체 비활성/등록삭제와 중복 없음이 완료됐습니다. 원본 초기 생성 호출과 일회spawner 구조로 즉시1:1대체 부재를 유지합니다. 장시간충원은 N7 미검증입니다. |
| N7 | 0/1 | UNVERIFIED | 원본 생성 direct call 및 manager198layout/594bounded frame 조사로 범위를 줄였으나 actor callback/다른 lifecycle/장시간 보충 여부는 전수 입증하지 못했습니다. |
| U1 | 1/1 | PASS | 현재 Loadout4667 및 실제 StartHunt→HUD 버튼에서 첫family·슬롯잠금·선택표시를 통과했습니다. |
| U2 | 1/1 | PASS | 현재 RopePlay 앞부분 실제pull cue/marker복구와 TouchCapture/BombMixed의 HP·READY/수집 표시를 완료했습니다. |
| U3 | 1/1 | PASS | fullAudit371이일반actor8의durability0/Overstretched표시와HP0 READY11의20무시→mark유지/waiting100%HUD를구분해통과했습니다.같은controller파단이항상actor표식을지우는것으로표시하지않습니다. |
| U4 | 1/1 | PASS | 현재 Session 및 EquipmentInput137 전체 PASS로 시간·날짜·탄약/장비재고 표시를 모델과 확인했습니다.10차 고정사본을 사용합니다. |
| U5 | 0/1 | UNVERIFIED | RopePlay는grade불일치fixture의새enclosure에서중단돼실제InputSystem mouse후반이현재도미실행입니다.다른rawAPI/HAND/UI/장비/secondfinger PASS만으로대체하지않습니다. |

## 남은6조건 — 프로그래머 전달

- **B4** 현재 완료할 소스로 실제 Restart→씬reload→Awake→재출발을 실행하고 save/backup hash 보존을 검증하십시오.
- **H4** 현재 native종 비용으로32/64/96 슬롯 잠금·정확히 채움·초과거부·중복수집을 다시 실행하십시오.
- **G5** payload byte2와10slot visual pool의 원본 getter/write/lifetime 경로를 추가 추적하고 생산 대응을 검증하십시오.
- **S5** 현재 MVID 실제 재로드에서0포획 저장/기존기록 유지/겨울경계/원본save+backuphash 보호를 검사하십시오.
- **N7** 원본 manager와 actor lifecycle의 간접 호출/활성슬롯 재사용을 추가 추적하기 전에는 상시충원 부재를 확정하지 마십시오.
- **U5** UI/viewport/무효좌표/secondfinger/toolchange에 각 controller phase가 중복입력을 소비하지 않는지 전체 입력테스트를 완주하십시오.

## 남은실패와검증한계

RopePlay의incompatible-grade 사례는산술전에boundFalse/pullingFalse/rateNull이었습니다.따라서grade산술자체의실패라고단정하지않습니다.12grademaximum산술과다른현재통합검사의capacity/내구0파단은R4근거로인정하되,해당suite뒤의실제capacity초과거부/정확히채움및InputSystem mouse는H4/U5미검증으로남깁니다.

## 설명정정

고정E4는HP0후보처리를원본과대조하는조건입니다.이전수정요구일부의HP0‘제외’는잘못된가정이었습니다.HP0도기하후보에포함되며actor상태별35처리를따릅니다.READY11기존표식보존과HP0비READY의새표식부여는각각새4FPS행렬과BombMixed로검증했습니다.배점·검증범위를바꾸지않았습니다.

R8 full-entry 원본정정기록도유지합니다.아직실제새씬재로드/live와G5/N7원본미확정범위는해결되지않았습니다.

세부근거: `Hunting_Planner_Iteration_13_2026-11-26.json`, `Hunting_Planner_Iteration_13_Evidence_Index.json`, `QA_13_Execution_Reports`.
