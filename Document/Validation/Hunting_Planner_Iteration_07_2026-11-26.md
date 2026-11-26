# 사냥 NDS 비교 — 기획자 독립 채점 7차

**79/100 — PASS46 · FAIL3 · UNVERIFIED8. 팀장 95점 이상 검토 조건 미충족.**

고정57조건과배점은 변경하지 않았습니다. 실제29그룹은21PASS/8FAIL이며 그룹통과율을점수로환산하지 않았습니다. 8차 수정본은 이평가에포함하지 않았습니다.

- Runtime: `b388c5c7-9836-4e1a-997d-4ded903e9301`
- Editor: `0d2191b6-7074-4aeb-90a0-20ea005560ca`
- 실제 실행 시작UTC: `2026-11-26T05:39:48.9484248Z`
- 고정 기준 SHA256: `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`
- 원본 소스 ZIP: `Document/Validation/Hunting_Iteration7_Source_Snapshot.zip` (126개 해시 일치, PDB114개 문서 체크섬 일치)
- 새 실제 SceneReload/live smoke: 미실행. 3차 기록은 재사용하지 않았습니다.

## 분야별 점수

| 분야 | 획득 | 만점 |
|---|---:|---:|
| 빌드·씬·재시작 | 8 | 10 |
| 둘러싸기 입력 | 8 | 10 |
| 로프 계산·실제 적용 | 20 | 20 |
| HP·손·메모리 용량 | 10 | 10 |
| 이동·은신 | 6 | 10 |
| 총 | 6 | 12 |
| 필드 장비 | 4 | 8 |
| 세션·시간·저장 | 6 | 8 |
| 생성 규칙 | 6 | 7 |
| 입력·HUD | 5 | 5 |

직전 독립5차83점에서 F4 수명/cleanup +2, E3 알림 후반 -2, M5 수면 blocker 회피 -2, G6 새발사경로 조준/재고 보호 -2로79점입니다. F2는 미확인에서 원본 불일치로 판정했으며 점수0은 같습니다.

## 원본 증거에 따른 정정

HP0와READY는서로다릅니다. 폭탄으로HP0이돼도반동종료/15tick대기만으로자동수집가능이되지않습니다. 실제state8→10→11 또는trap도착이READY를설정합니다. FSM→poison/회복common→parenttimer 순서를기준으로판정했습니다. 이정정은고정기준/배점변경이아닙니다.

새상태행렬은528개원본controlled실행중446완료/82delegated또는미모델링꼬리를명시합니다. 미완료꼬리를전체원본시뮬레이션성공으로세지않았습니다.

## 실제 실패 원인과 재검증

### NaturalRest / AnimalAvoidance / TouchCapture (3)

분류: fixture/표현 동기화 계약. fatigue.Advance 후 Tick(0)으로 수면 표현 동기화를 기대했으나7차 wrapper가 delta<=0에서 반환합니다. 양수tick 자연수면 고장으로 단정하지 않습니다.

요구: 시간·FSM·RNG를 전진하지 않는 표현 동기화 또는 실제 양수tick 준비를 검증하고 세 그룹을 끝까지 재실행합니다.

### NativeBombTimeline

분류: 미확정 실제 교차 경계. 28개 controller 시나리오는 완료했으나 mixed tick338 READY assert가 실패했습니다.

요구: 현재state/HP/READY/parenttimer/pendingevent/피로를 기록하고 원본 단계와 비교합니다. 실제 Hand 수집까지 완료해야 합니다.

### GunInventory

분류: 원본 timer 기대가 낡은 fixture. parenttimer0에도 state9는 다음FSM까지 유지됩니다. 160행 기대는 이를 생략합니다. 후반201행의 HP피해 즉시READY 기대도 원본과 불일치합니다.

요구: 0도달과 다음tickexit를 분리하고 READY는 실제capture 경로로 준비합니다. 조준/재고/산탄 후반 검사를 완주합니다.

### HidingReturn

분류: hide 진입frame 잔여tick 기대 재검증. .05초 접근frame 안에 숨은 뒤 잔여tick이 소비되는데 fixture는 전체 잔여시간을 기대합니다.

요구: 진입tick과 이후tick을 명시하고3종refuge의 같은단계 동일delay를 비교합니다.

### NativeHiddenCounters

분류: float/direct tick carry 진단 필요. 1/60 float를 여러 wrapper에서 누적한 .000042 잔여가 strict허용치를 초과한 가능성입니다. 실제Area경로의 중복 carry 문제가 해소된 것으로 간주하지 않습니다.

요구: native one-tick 진입점을 명확히 하고 direct/Area 두 경로와 복귀후잔여tick matrix를 다시 검사합니다.

### NativeTouch

분류: 원본 기하와 fixture 위치 불일치. empty로 의도한 루프가 ±48 원본 판정·비대칭중심·카메라scale에서는 비어 있지 않았습니다.

요구: 모든후보 기하탈락을 fixture가 먼저 assert한 뒤 event16 및성공loop 주변강도2/state7후퇴까지 실행합니다.

## 프로그래머에게 전달하는 미완료 조건

| 기준 | 상태 | 점수 | 수정·검증 요구 |
|---|---|---:|---|
| B4 | UNVERIFIED | 0/2 | 최종 수정본 MVID에서 production Restart → 실제 새 씬 Awake → 실제 새 출발을 재검사하십시오. 원본 save/backup byte hash와 생성 개체·입력·장비 중복 여부까지 남기십시오. |
| E3 | UNVERIFIED | 0/2 | 원본 기하 helper로 모든 후보가 탈락함을 사전 확인한 empty-loop를 사용하십시오. 이어서 선택 개체만 mark35, 다른 후보의 강도2 알림, 실제 state7 목적지·기본속도2배·gun 거부·도착 다음 상태까지 완주하십시오. |
| M4 | UNVERIFIED | 0/2 | Area60Hz→Agent 경로와 독립 direct tick 경로의 시간 계약을 분리하십시오. float 오차만 허용치를 넓혀 은폐하지 말고 active/delayed poison·HP0·기존 carry·pause·첫 tick 복귀 후 같은 frame 잔여 tick 32조합을 재실행하십시오. 선택한 native 셀 점유 시 대기, 작은 blocker 제거 후 동일 셀 복귀 및 원래 renderer/collider 상태도 완주하십시오. |
| M5 | UNVERIFIED | 0/2 | Tick(0)은 시간/FSM/RNG를 진행하지 않으면서 표현 사전조건을 동기화하는지 검증하거나, 실제 양수 tick으로 자연 수면을 준비하십시오. 그런 뒤 수면 blocker·마주 오는 두 개체·숲 10개·기존 겹침 분리·은신 도달 전체를 재실행하십시오. |
| G4 | FAIL | 0/2 | 고정 20-state×event 행렬의 수락/거부와 timer0/1·HP0/1·원본 fatigue clamp를 production dispatcher에서 교정하고 원본 실행과 실제 Area 4FPS를 대조하십시오. state4 Sleep46은 80% 적용 후70% clamp, mark35는 clamp 없음; state9 timer0도 mark35만 expiry보다 먼저입니다. |
| G5 | UNVERIFIED | 0/2 | 원본 payload byte2 작성/전달/재사용 및 10개 visual pool 생성·포화·반환을 추적하고 동일 사례를 검사하십시오. 실제 중심+6표본과 여러 pellet의 개체별 event46 중복 방지를 새 MVID에서 재실행하십시오. |
| G6 | UNVERIFIED | 0/2 | 원본 timer0 상태 유지와 다음 tick exit를 각각 assert하고 뒤의 조준/재고 보호 검사를 끝까지 실행하십시오. 201행 HP 피해 즉시 READY 기대도 제거하고 실제 state8→10→11로 READY를 준비한 뒤 총 거부를 검사하십시오. |
| F2 | FAIL | 0/2 | food inactive/마지막 portion/fullness 경계와 일반 중간 bite 각각에 35/46/53/55/58을 같은 tick에 넣어 원본 비교하십시오. light/decoy 수락 확률·재시도·최근접·지속 source·도착/이탈 후 재접근까지 실제 상태 전이를 완주하고, animation helper만으로 전체를 대체하지 마십시오. |
| F3 | FAIL | 0/2 | 원본 field 허용 행렬과 timer0/1·HP0/1 경계를 먼저 일치시키십시오. Mixed338은 state/HP/READY/parent timer/queued event/기존 fatigue를 모두 기록해 원인을 확정하고 실제 Hand 누름1회 수집까지 완주하십시오. HP0만으로 READY를 만드는 우회는 금지합니다. |
| S5 | UNVERIFIED | 0/2 | 최종 현재 MVID에서 포획 이력 보존·포획0 종료 저장·계절/연도 경계·실제 SceneManager reload→Awake→재출발을 검사하십시오. 실제 save/backup byte hash 복구를 검증해야 합니다. |
| N7 | UNVERIFIED | 0/1 | 일반 사냥에서 시간대 전환·개체 이탈·포획 후 긴 경과의 원본 실행추적 또는 기존 개체 슬롯 재사용 경로까지 정적 증명을 확보하십시오. |

F4는부분실행을정확히한정해PASS입니다. 실패한BombTimeline의앞선28개완료시나리오에서실제10slot/state/count와단일·2개완전반환을4FPS로검사했고, 별도FieldStates·배치·gesture에서Light4860/minetcleanup/무임의TTL/교체/재고를확인했습니다. mixedREADY와Hand후반은F3에서실패로남아있으며통합그룹전체를PASS로바꾸지않았습니다.

## 모든 고정 기준의 판정

| 기준 | 배점 | 상태 | 획득 | 판정 근거 |
|---|---:|---|---:|---|
| B1 | 2 | PASS | 2 | 7차 Runtime b388c5c7 실제 로드와 관리 컴파일을 확인했습니다. 원본 ZIP 126개 해시 및 PDB 114개 문서 체크섬으로 이번 실행과 소스를 묶었습니다. |
| B2 | 2 | PASS | 2 | 7차 Editor 0d2191b6 컴파일 및 29개 메뉴 fixture 실행을 확인했습니다. 테스트의 기능 실패는 해당 기준에서 별도 판정합니다. |
| B3 | 2 | PASS | 2 | 실제 HuntingGround 초기화와 현재 로프 audit 150개 조건에서 필수 구성요소 및 데이터 참조를 확인했습니다. |
| B4 | 2 | UNVERIFIED | 0 | 실제 씬 Reload 20개 검사는 3차 MVID 기록뿐입니다. 7차는 상태 wrapper/READY/입력 및 60Hz runner가 변경되어 예전 재시작 증거를 승계할 수 없습니다. SessionScene 그룹은 실제 SceneManager 재로딩을 대체하지 않습니다. |
| B5 | 2 | PASS | 2 | 현재 버전에서도 잘못된 JSON과 두 번째 개체 생성 실패의 rollback 및 재시도 13조건을 완주했습니다. |
| E1 | 2 | PASS | 2 | 실제 샘플러와 저장 ARM 결과 및 경계 검증. |
| E2 | 2 | PASS | 2 | 원본 1,004개 기하 벡터 및 현재 RopePlay의 폐곡선/미완성 입력 검사가 통과했습니다. 별도 empty-loop 알림 fixture의 위치 구성 실패는 E3에서 재검증합니다. |
| E3 | 2 | UNVERIFIED | 0 | 현재 RopeAudit에서 후보 순서·복수 표식·단일 grip은 통과했고 NativeTouch 앞선 71조건도 통과했습니다. 그러나 empty-loop event16 검사가 실패하여 후속 성공 루프의 주변 개체 알림 및 state7 실제 후퇴까지 완주하지 못했습니다. 원인은 native ±48 판정에 비추어 실제로 비어 있지 않은 fixture 배치로 진단됐으며 생산 기하 결함으로 단정하지 않습니다. |
| E4 | 2 | PASS | 2 | 현재 RopePlay 및 전체 audit에서 HP0 후보 포함, 표식/그리기 종료와 재마킹을 확인했습니다. HP0와 READY는 별도 상태이며 폭탄 직후 자동 READY를 뜻하지 않습니다. |
| E5 | 2 | PASS | 2 | 현재 전체 audit에서 대상 해제·재터치·도구 변경·다중 표식 보존 및 단일 grip 전환을 완주했습니다. |
| R1 | 2 | PASS | 2 | 360 초기화 사례 일치. |
| R2 | 2 | PASS | 2 | 1,800 원본 Step 및 동일 WorldDistance 진입 사례 일치. |
| R3 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 이번audit가대각160경계,빠른stretch-release,159.5→160.4 반tick투영변화와강제이동전과신장파단까지모두통과. |
| R4 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. RopePlay61 및 StationaryHold47: 등급 상태용량/장력 소모·호환되지 않는 로프·실제 292번째 tick 내구0 파단과 FPS 내구 일치 통과. |
| R5 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 슬랙 회복량과 무피해 구간 검사. |
| R6 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 30/60/120/144FPS 실제 이동 분할 확인. 곡면/3D 표현은 별도. |
| R7 | 2 | PASS | 2 | 현재 nativeSeed 기반 3,600프레임 및 실제 loop→retouch 70프레임 검사가 통과했습니다. brace 중 추가 wear·강제이동 중지·해제 후 3px 이동 및 절반 flee를 확인했고, NativeTouch 앞선 완료 부분에서 재마킹 중 brace RNG/countdown 동결과 추가 wear 지속도 확인했습니다. |
| R8 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. audit 앞부분에서 재잡기/도구전환/재그리기 시 HP·내구도 유지와 fractional damage 초기화·slack capacity를 모두 통과. |
| R9 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 고정 손 위치에서 30/60/120/144FPS HP68·내구710이 원본60tick과 일치. 실제 일반 장력292tick 파단도 RopePlay에서 통과. |
| R10 | 2 | PASS | 2 | 7차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 이번audit후반에서30/60/120/144FPS연속강제이동,HP0소수frame당김·내구소모유지·과신장파단을통과. 마지막gun assertion실패이전에실행된범위만인정. |
| H1 | 2 | PASS | 2 | 현재 RopePlay의 정수 회복량·361-counter와 NativeReactionOrder 628조건이 통과했습니다. 새 원본 wrapper 근거에 따라 FSM → poison/recovery common → parent timer 순서를 적용한 4FPS 경계 결과를 사용합니다. |
| H2 | 2 | PASS | 2 | 원본 READY flag와 HP0를 구분했습니다. NativeReactionOrder의 state8→10(15 countdown)→11 및 state11 HP499→common549→다음 FSM에서 READY 해제를 4FPS로 대조해 통과했습니다. Mixed Bomb→Rope→Hand 실패는 별도 F3 교차상태 차단 사항으로 남습니다. |
| H3 | 2 | PASS | 2 | 현재 전체 RopeAudit에서 READY 대상의 Hand 누름 수집 및 release 중복 방지가 통과했습니다. 별도 일반 Capture fixture는 피로 사전조건에서 멈췄지만 이 Hand 수집 조건은 독립 실제 입력 검사로 완료했습니다. |
| H4 | 2 | PASS | 2 | 현재 native 종별 비용으로 32/64/96G 선택·잠금·초과 거부·정확히 채움·수집 후 삭제·중복 방지를 실제 전체 audit에서 확인했습니다. |
| H5 | 2 | PASS | 2 | 142개 원본 종의 ID/메모리비용/단계/반응을 실제 Configure에 적용하고 검사. 원본값은별도 NOAH species 테이블이며15개모델은표현용대체로분리. |
| M1 | 2 | PASS | 2 | NativeRoaming 현재 그룹이 원본 seeded idle/slow-fast/목표·속도·피로·배고픔·social follow 및 light 목적지/휴식 경로를 완주했습니다. NaturalRest fixture의 Tick(0) 표현 동기화 실패를 양수 tick의 자연 휴식 전체 고장으로 단정하지 않습니다. |
| M2 | 2 | PASS | 2 | 원본 양수HP·포획 표식 허용·경계/특수지형 은신 조건과 3D HidePoint 대응을 유지합니다. 현재 RefugeNav는 통과하고 HidingReturn도 진입 후 잔여시간 비교에서 중단되어 비위협 금지/입구 접근/은신 진입과 복귀 카운터 문제를 분리합니다. |
| M3 | 2 | PASS | 2 | 현재 NativeRefuge 보고서에서 stage0..6의 threshold 0/200/400/800/1600/2400/3200 이후 첫 tick 복귀를 모두 통과했습니다. 후반 active-poison carry 실패는 M4에 남깁니다. |
| M4 | 2 | UNVERIFIED | 0 | 현재 10,521조건까지 stage0..6 및 HP0 숨김 동결이 통과했으나 active-poison 복귀 carry 비교에서 중단했습니다. direct float 1/60의 중복 carry 누적 가능성과 실제 Area runner 경로를 아직 분리 검증하지 못했습니다. 뒤의 공통 순서/남은 tick/선택 셀 blocker 복귀 검사는 이번 실행에서 완주되지 않았습니다. |
| M5 | 2 | UNVERIFIED | 0 | 현재 RefugeNav/확장 바다는 통과했지만 AnimalAvoidance가 잠든 blocker 준비에서 실패했습니다. 변경된 Tick wrapper에서 수면 개체 회피와 그 뒤의 숲/겹침 분리 조건을 현재 MVID로 완주하지 못했습니다. fixture Tick(0) 동기화 문제와 실제 이동 충돌 결함을 구분합니다. |
| G1 | 2 | PASS | 2 | 현재 GunContracts가 12행 카탈로그·원본 수치 검사를 완료한 뒤 GunPlay에서 별도 실패했습니다. 정적 카탈로그 조건 자체는 통과입니다. |
| G2 | 2 | PASS | 2 | 현재 원본 GunContracts와 RopeAudit 마지막 구간의 실제 Fire event46 큐/재발사 거부/마지막 탄약/빈 탄창 재시도 간격이 통과했습니다. |
| G3 | 2 | PASS | 2 | 현재 GunPlay 실패 이전에 class별 정지·60→30경과→누적120 재설정·900상한을 확인했고 독립 NativeGunState도 통과했습니다. 상태별 입력 우선순위 결함은 G4에 남깁니다. |
| G4 | 2 | FAIL | 0 | 7차 NativeGunState 및 실제 BombReaction 1,408조건은 통과하여 과거 state15/6/7 공백 일부를 해소했습니다. 그러나 새 원본 전체 행렬과 ZIP 비교에서 state9의 timer0 mark35 우선, state14의 expiry/HP0 선행 및 gun 거부, state4의 이벤트 후 피로70% clamp, state17/19의 counter1 이벤트 선행이 아직 불일치합니다. 실제 PASS인 부분만으로 전체 상태 기준을 합격시키지 않습니다. |
| G5 | 2 | UNVERIFIED | 0 | payload byte2의 초기화/재사용 의미와 10개 시각 슬롯 포화·반환은 여전히 원본 근거가 닫히지 않았습니다. 이번 OldGunInventory는 160행에서 멈춰 뒤의 실제 scatter 중복 검사도 실행되지 않았습니다. 이전 부분 PASS를 전체로 확대하지 않습니다. |
| G6 | 2 | UNVERIFIED | 0 | 이번 OldGunInventory는 원본 timer0→다음 tick 전이와 충돌하는 160행 기대에서 중단했습니다. 173행 이후의 NaN/화면 밖/HUD/pause 조준 검사가 새 event-queue 생산 경로에서 실행되지 않아 재검증을 열었습니다. 현재 RopeAudit는 정상1발·cooldown·빈 탄창만 별도로 통과합니다. |
| F1 | 2 | PASS | 2 | 22종 카탈로그·기본 피해·반경/길이 순수규칙과 현재 NativeFieldStates 전체 검사가 통과했습니다. |
| F2 | 2 | FAIL | 0 | 음식 애니메이션/부분 소비 및 light/decoy 기본 흐름은 실제 그룹에서 통과했습니다. 그러나 원본 state5는 새 bite frame의 음식 없음/마지막 portion/fullness 도달을 이벤트 조회보다 먼저 처리해 그 tick 입력을 삼킵니다. 7차 ZIP의 TickFieldEffects→TickGunFollowup은 식사 종료 전에 입력을 처리하여 이 교차 조건이 불일치합니다. |
| F3 | 2 | FAIL | 0 | NormalWire 원본 정수 정규화 경계와 새 NativeFieldStates/BombReaction은 통과했습니다. 하지만 새 원본 state14의 timer/HP0 우선 및 4/17/19의 field 이벤트 순서가 아직 불일치하고, 실제 Bomb→Rope→Hand는 tick338 READY 기대에서 실패해 최종 실제 Hand 수집이 실행되지 않았습니다. |
| F4 | 2 | PASS | 2 | 실제 BaitWire/FieldStates/DecoyGesture/WireGesture가 완주했습니다. Light는 4,859 유지→4,860 제거, food/mine/trap 무임의 TTL, mine damage 후 슬롯 유지→cleanup 반환, wire 세 번째 시작 교체와 재고, decoy 두 번째 touch 확정을 확인했습니다. BombTimeline 전체는 실패지만 앞선 28개 시나리오/323,866조건에서 실제 배치·10-slot controller count/state와 단일/2개 폭탄의 완전 반환을 4FPS로 완료했습니다. 뒤의 mixed READY 실패는 F3에 남기며 해당 통합 그룹 전체 PASS라고 쓰지 않습니다. |
| S1 | 1 | PASS | 1 | 원본 raw timer와 같은 명시60Hz scheduler/time-input 기준의 72,066 독립 조건 및 현재 Session47/15를 통과했습니다. 실제 NDS59.826Hz 벽시계 측정과 동일하다고 주장하지 않습니다. |
| S2 | 1 | PASS | 1 | 원본 상수와 실제 달력 순수 클래스366조건 검증. |
| S3 | 2 | PASS | 2 | 원본0x0211A238과 실제 경계·소수분·초과프레임 제한 검증. |
| S4 | 2 | PASS | 2 | 현재 Session15 및 Departure13, Loadout4,667 검사를 통해 준비·진행·종료·pause와 장비 잠금의 기본 계약을 확인했습니다. |
| S5 | 2 | UNVERIFIED | 0 | 현재 archive/session fixture는 PASS지만 7차 MVID의 실제 씬 재진입/원본 파일 복원 검사는 없습니다. 3차 실제 reload 결과를 새 wrapper/cleanup 구현에 그대로 전용하지 않습니다. |
| N1 | 1 | PASS | 1 | 128표/1342행 변환과48개 실제 BuildPlan 케이스 확인. |
| N2 | 1 | PASS | 1 | 원본ID0x13포함4096계획에서원본제외종이추가생성되지않음,동일종추가·새개체초기화·상한·roll분기확인. |
| N3 | 1 | PASS | 1 | 원본128표/142종의가중ticket에서추첨한ID가실제개체profile을결정. authored15종가중치를원본확률로주장하는경로를대체. |
| N4 | 1 | PASS | 1 | map*4+season 원본 정적 근거 및4계절 실제 BuildPlan 검사. |
| N5 | 1 | PASS | 1 | 48seed 계획 및 실제 등록 개체수 일치, 겹침 간격 검사. |
| N6 | 1 | PASS | 1 | 원본 포획완료 경로와 현재 일회 생성/손 회수 검증. |
| N7 | 1 | UNVERIFIED | 0 | 원본 일반 사냥 목록 생성 직접호출3곳은 진입 초기화에만 존재. 조사 도구가 간접호출·기존슬롯 종변경/재활성화·전체프레임 실행을 제외하므로 장시간 보충 부재까지 입증되지는 않음. |
| U1 | 1 | PASS | 1 | 현재 Loadout4,667과 EquipmentInput 전체가 통과했습니다. 첫 family 등록, Food/Decoy/Light 공존, 실제 StartHunt와 HUD 선택/잠금을 확인했습니다. |
| U2 | 1 | PASS | 1 | 현재 전체 RopeAudit에서 상태별 HP·표식·끌기·READY와 Hand 표시 검사가 통과했습니다. mixed 교차 경로의 미완료는 F3에 별도 남깁니다. |
| U3 | 1 | PASS | 1 | 현재 RopePlay/Hold 및 전체 audit에서 durability0/거리초과/HP0 유지의 실제 원인과 reach/HUD 표시를 통과했습니다. |
| U4 | 1 | PASS | 1 | 현재 Session 및 EquipmentInput 전체에서 시간·날짜·탄약/장비 재고 표시를 확인했습니다. |
| U5 | 1 | PASS | 1 | 현재 실제 InputSystem 기반 RopePlay/EquipmentInput/DecoyGesture에서 UI 차단·touch/mouse·release 소유권 검사가 통과했습니다. Gun.Fire의 추가 invalid-aim 경로는 G6에서 별도로 재검증합니다. |

각조건의정확한원본기준문구·증거파일·수정요구는동명JSON에포함했습니다. 검증파일의고정사본과SHA256은 `Hunting_Planner_Iteration_07_Evidence_Index.json`에있습니다.

팀장검토진입은현재불가입니다. 수정후같은57조건으로재검증하고, 최신소스/어셈블리증명과실제씬재시작·라이브검증을갱신해야합니다.
