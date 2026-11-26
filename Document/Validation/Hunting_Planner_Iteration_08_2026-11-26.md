# 사냥 NDS 비교 — 기획자 독립 채점 8차

**83/100 — PASS48 · FAIL4 · UNVERIFIED5. 팀장95점 이상 검토 조건 미충족.**

57개 조건의 배점과 검증범위를 유지했습니다. R8의 잘못된 원본 추정은 아래 정정 기록으로 명시했습니다. 실제30그룹은27PASS/3FAIL이며, 그룹 통과율을 점수로 환산하지 않았습니다. 현재9차 수정은 평가하지 않았습니다.

- Runtime: `f7805e98-bf41-4ac6-97da-f16227c1052a`
- Editor: `ae22ef75-fb76-4fcc-89ee-c43e174c56d0`
- 실행UTC: `2026-11-26T05:57:44.2017434Z`
- 역사적 루브릭 보존SHA256: `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`
- ZIP 내 manifest127개 파일 해시를 모두 독립 확인했습니다. 추가1개 항목은 manifest 자체입니다. PDB115개 문서 체크섬이 일치합니다.
- 새 실제 SceneReload/live smoke는 미실행입니다.

## 점수 변화

7차79점에서 M4 은신 복귀+2, M5 회피+2, G6 총 입력 보호+2를 회복했습니다. 새 원본 증거로 R8 놓기/재터치의 state10 회복 누락을 확인해2점을 다시 열었습니다. 결과는83점입니다.

| 분야 | 획득 | 만점 |
|---|---:|---:|
| 빌드·씬·재시작 | 8 | 10 |
| 둘러싸기 입력 | 8 | 10 |
| 로프 계산·실제 적용 | 18 | 20 |
| HP·손·메모리 용량 | 10 | 10 |
| 이동·은신 | 10 | 10 |
| 총 | 8 | 12 |
| 필드 장비 | 4 | 8 |
| 세션·시간·저장 | 6 | 8 |
| 생성 규칙 | 6 | 7 |
| 입력·HUD | 5 | 5 |

## R8 원본 추정 오류 정정

기존 R8의 “내구 보존”은 transition-only 관측을 전체 release에 확대했던 오류입니다. 원본 waiting1 entry `0x02119038`은 내구/용량/최대를 선택된 rope byte×60으로 재설정합니다. entry에서는 fractional carry를 유지하지만 다음 marked-retouch가 rate/carry를 초기화합니다. 추가 원본 entry3개와 retouch3개로 이 차이를 확인했습니다.

따라서 역사적 `frozen_definition`과 hash는 기록으로 보존하되, **정의가 완전히 불변이라고 주장하지 않습니다. 배점·검증범위를 유지하면서 잘못된 원본 전제를 정정했습니다.** R8은 이번에도 FAIL0점입니다.

원본 actor는18/20 뒤 state10에서15tick 회복과 감쇠 관성을 실행하고 saved8/11로 복귀합니다. 재터치 후 rope 산술/HP/wear는 재개할 수 있지만 actor35/17/19/37 명령은 거부합니다.8차 구현에는 이 분리가 없습니다. 관성 entry가 읽는 actor+6C/+70의 producer는 미확정이므로 이를 직전프레임 이동량이라고 단정하지 않습니다.

일반stylus 경로만 원본 실행으로 확정했습니다. 대체global 입력mode를 pause/tool-switch 의미로 추정하지 않습니다. Source9에서 작성한 helper 또는 통합코드는 이번 점수에 반영하지 않았습니다.

## 실제 실패3개

- **NativeFieldStates — Spark 만료 경계 기대/생산 원인 분리 필요:** 367행 shock→paralysis 기대 실패. 후반magnet/wire/trap 실행중단. timer0과다음FSM 경계의원본 근거로수정하고후반을완주합니다.
- **TouchCapture — 원본과다른fixture 기대:** 141행HP피해직후READY 기대. 원본HP0≠READY 및독립mixed 실제수집PASS와구분합니다. 실제8→10→11를준비한후Hand누름/release중복검사를재실행합니다.
- **NativeTouch — 화면밖fixture 좌표:** success-neighbor screen y=-209.46, owned=False, sample0; event35/16생산경로에진입하지못함. empty-loop는완료. 전체loop viewport/UI/ownership사전조건후성공알림및state7전구간을검증합니다.

TouchCapture의 잘못된즉시READY 기대와 별개로, BombTimeline은29개 시나리오/323,871조건 및 실제Bomb→Rope→READY→Hand1회 수집까지 통과했습니다. NativeTouch는empty-loop만 새로 완료했고 성공루프 주변알림/state7 후퇴는 아직 완료되지 않았습니다.

## 프로그래머에게 전달하는 미완료 조건

| 기준 | 상태 | 배점 | 수정·검증 요구 |
|---|---|---:|---|
| B4 | UNVERIFIED | 2 | 최종 현재 MVID에서 production Restart, 실제 새 씬 Awake와 새 출발을 검사하십시오. 원본 save/backup byte hash와 개체·입력·장비 중복 여부를 남기십시오. |
| E3 | UNVERIFIED | 2 | 카메라 투영 뒤 전체 루프가 gameplay viewport 안이며 UI와 겹치지 않고 입력을 소유했는지 먼저 assert하십시오. 같은 조건에서 선택35/주변16, 강도2→state7의 원본 목적지/속도2배/gun 거부/도착 다음 idle update까지 완주하십시오. |
| R8 | FAIL | 2 | waiting1 full-entry의내구/용량/최대 reset과retouch rate/carry reset을서로구분하고HP·mark·saved를검증하십시오.18 양수HP/HP0,20 기존saved유지,entry timer15→14/15번째0/16번째saved전이,막힌셀에서도관성반감,actor10 재터치시rope HP/wear는적용되되35/17/19/37은거부됨을실제4FPS로대조하십시오. 관성기준actor+6C/+70 producer를추적하기전직전프레임좌표로대체해원본일치라주장하면안됩니다. |
| G4 | FAIL | 2 | state17/19의 timer1 이벤트 선행과 종료tick 새idle update를 원본처럼 구현하십시오.4FPS에서46/53/55/58뿐 아니라 idle만 받는16/54/56도 대조하고 RNG/피로/lure flag/실제이벤트수락을 확인하십시오.9 timer0 mark35·14 expiry/HP0·4 clamp도 같은 실제runner 행렬로 재실행하십시오. |
| G5 | UNVERIFIED | 2 | 원본 payload byte2의 작성/전달/재사용 및10visual pool의 생성/포화/반환을 추적하고 실제 동일사례를 검증하십시오. 남은2점을 산탄 기하 부분PASS만으로 부여할 수 없습니다. |
| F2 | FAIL | 2 | food 이벤트 경계는 실제Area 4FPS 교차검사까지 유지하고 light19 만료tick의새idle update/RNG/피로와17/19 이벤트 선행을 수정하십시오. persistent light/decoy 수락·재시도·최근접·source 만료/재설치·범위이탈 후 재접근도 함께 재검증하십시오. |
| F3 | FAIL | 2 | Spark timer0과 다음FSM 전이를 원본으로 확인해 fixture 기대와 생산 상태를 구분하십시오. 같은stage/저항/HP에서14→17 및17종료/입력 우선순위를 실제4FPS로 닫고 뒤의magnet 유지/해제·정상wire 후퇴·trap 접근/READY/Hand를 끝까지 다시 실행하십시오. |
| S5 | UNVERIFIED | 2 | 최종 현재MVID에서 기존 포획 보존·포획0 종료저장·계절/연도경계·실제SceneReload→Awake→새출발과원본save/backup hash복구를검증하십시오. |
| N7 | UNVERIFIED | 1 | 일반 사냥에서 시간대 전환·개체 이탈·포획 후 긴 경과의 원본 실행추적 또는 기존 개체 슬롯 재사용 경로까지 정적 증명을 확보하십시오. |

## 모든 고정 기준 판정

| 기준 | 배점 | 상태 | 획득 | 근거 |
|---|---:|---|---:|---|
| B1 | 2 | PASS | 2 | 현재 Runtime f7805e98의 실제 Unity 로드와 실행을 확인했습니다. manifest127개 파일의 ZIP 해시를 독립 대조했고, PDB115개 문서 체크섬이 현재 로드된 어셈블리와 소스를 묶습니다. |
| B2 | 2 | PASS | 2 | 현재 Editor ae22ef75가 실제 로드되어30개 fixture를 실행했습니다. 기능 실패3개는 해당 조건에서 별도 평가합니다. |
| B3 | 2 | PASS | 2 | 실제 HuntingGround 초기화와 현재 로프 audit 150개 조건에서 필수 구성요소 및 데이터 참조를 확인했습니다. |
| B4 | 2 | UNVERIFIED | 0 | 최신8차 MVID로 실제 SceneManager reload→새 Awake→재출발은 실행되지 않았습니다. SessionScene의 상태 전이는 실제 씬 재생성 증거를 대신하지 못합니다. |
| B5 | 2 | PASS | 2 | 현재 버전에서도 잘못된 JSON과 두 번째 개체 생성 실패의 rollback 및 재시도 13조건을 완주했습니다. |
| E1 | 2 | PASS | 2 | 실제 샘플러와 저장 ARM 결과 및 경계 검증. |
| E2 | 2 | PASS | 2 | 원본 1,004개 기하 벡터 및 현재 RopePlay의 폐곡선/미완성 입력 검사가 통과했습니다. 별도 empty-loop 알림 fixture의 위치 구성 실패는 E3에서 재검증합니다. |
| E3 | 2 | UNVERIFIED | 0 | empty-loop는 원본 ±48 범위 사전검사 후 실제 event16/강도1/state3까지 통과했습니다. 그러나 다음 success-neighbor loop가 screen y=-209에서 시작해 owned=False/sample0으로 실패했습니다. 성공 루프의 선택35/주변16 및 실제 state7 전체 후퇴는 이번에도 미실행입니다. 생산 알림 결함으로 단정하지 않습니다. |
| E4 | 2 | PASS | 2 | 현재 RopePlay 및 전체 audit에서 HP0 후보 포함, 표식/그리기 종료와 재마킹을 확인했습니다. HP0와 READY는 별도 상태이며 폭탄 직후 자동 READY를 뜻하지 않습니다. |
| E5 | 2 | PASS | 2 | 현재 전체 audit에서 대상 해제·재터치·도구 변경·다중 표식 보존 및 단일 grip 전환을 완주했습니다. |
| R1 | 2 | PASS | 2 | 360 초기화 사례 일치. |
| R2 | 2 | PASS | 2 | 1,800 원본 Step 및 동일 WorldDistance 진입 사례 일치. |
| R3 | 2 | PASS | 2 | 8차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 이번audit가대각160경계,빠른stretch-release,159.5→160.4 반tick투영변화와강제이동전과신장파단까지모두통과. 이번 PASS는 해당 거리/HP/내구 산술과 실제 held 입력 범위이며, 놓기18·파단20 이후 actor 회복 상태는 R8에서 FAIL로 분리했습니다. |
| R4 | 2 | PASS | 2 | 8차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. RopePlay61 및 StationaryHold47: 등급 상태용량/장력 소모·호환되지 않는 로프·실제 292번째 tick 내구0 파단과 FPS 내구 일치 통과. 이번 PASS는 해당 거리/HP/내구 산술과 실제 held 입력 범위이며, 놓기18·파단20 이후 actor 회복 상태는 R8에서 FAIL로 분리했습니다. |
| R5 | 2 | PASS | 2 | 8차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 슬랙 회복량과 무피해 구간 검사. 이번 PASS는 해당 거리/HP/내구 산술과 실제 held 입력 범위이며, 놓기18·파단20 이후 actor 회복 상태는 R8에서 FAIL로 분리했습니다. |
| R6 | 2 | PASS | 2 | 8차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 30/60/120/144FPS 실제 이동 분할 확인. 곡면/3D 표현은 별도. 이번 PASS는 해당 거리/HP/내구 산술과 실제 held 입력 범위이며, 놓기18·파단20 이후 actor 회복 상태는 R8에서 FAIL로 분리했습니다. |
| R7 | 2 | PASS | 2 | 현재 nativeSeed 기반 3,600프레임 및 실제 loop→retouch 70프레임 검사가 통과했습니다. brace 중 추가 wear·강제이동 중지·해제 후 3px 이동 및 절반 flee를 확인했고, NativeTouch 앞선 완료 부분에서 재마킹 중 brace RNG/countdown 동결과 추가 wear 지속도 확인했습니다. |
| R8 | 2 | FAIL | 0 | 새 원본 감사에서18/20 뒤 waiting1 entry가 remaining/capacity/maximum을 선택byte×60으로 재설정하고, retouch가rate/carry를초기화함을 확인했습니다. 앞선 transition-only의내구보존은전체처리의보존이아니었습니다. 또한 actor8→state10(saved/mark분기)·15tick회복·감쇠관성·재터치의rope산술/actor명령수락분리가8차에서누락됐습니다. R8의잘못된원본전제는별도erratum으로정정하며이번FAIL은유지합니다. |
| R9 | 2 | PASS | 2 | 8차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 고정 손 위치에서 30/60/120/144FPS HP68·내구710이 원본60tick과 일치. 실제 일반 장력292tick 파단도 RopePlay에서 통과. 이번 PASS는 해당 거리/HP/내구 산술과 실제 held 입력 범위이며, 놓기18·파단20 이후 actor 회복 상태는 R8에서 FAIL로 분리했습니다. |
| R10 | 2 | PASS | 2 | 8차 RopePlay·StationaryHold 및 전체 RopeAudit 150조건을 완주했습니다. 이번audit후반에서30/60/120/144FPS연속강제이동,HP0소수frame당김·내구소모유지·과신장파단을통과. 마지막gun assertion실패이전에실행된범위만인정. 이번 PASS는 해당 거리/HP/내구 산술과 실제 held 입력 범위이며, 놓기18·파단20 이후 actor 회복 상태는 R8에서 FAIL로 분리했습니다. |
| H1 | 2 | PASS | 2 | 현재 RopePlay의 정수 회복량·361-counter와 NativeReactionOrder 628조건이 통과했습니다. 새 원본 wrapper 근거에 따라 FSM → poison/recovery common → parent timer 순서를 적용한 4FPS 경계 결과를 사용합니다. |
| H2 | 2 | PASS | 2 | 현재 NativeReactionOrder628조건과 새 BombTimeline mixed실입력 경로를 통과했습니다. state8→10→11과 READY의50% 회복 경계는HP0 자체와 구분됩니다. 이번 mixed도 실제tick338 READY 후 Hand1회 수집까지 완료했습니다. |
| H3 | 2 | PASS | 2 | 전체 RopeAudit 및 BombTimeline의 실제 Bomb→Rope→Hand에서 누름1회 수집/release 중복 방지를 통과했습니다. 일반 TouchCapture141행은 HP 피해 즉시READY를 기대하는 낡은 fixture로 실패했으며 독립적으로 완료한 실제 Hand 검사를 무효화하지 않습니다. |
| H4 | 2 | PASS | 2 | 현재 native 종별 비용으로 32/64/96G 선택·잠금·초과 거부·정확히 채움·수집 후 삭제·중복 방지를 실제 전체 audit에서 확인했습니다. |
| H5 | 2 | PASS | 2 | 142개 원본 종의 ID/메모리비용/단계/반응을 실제 Configure에 적용하고 검사. 원본값은별도 NOAH species 테이블이며15개모델은표현용대체로분리. |
| M1 | 2 | PASS | 2 | 현재 NativeRoaming 및 NaturalRest가 실제 완주했습니다. seeded 상태·속도·피로·사회 접근과 자연 휴식 표현을 확인했고 Tick0 동기화 실패는 해소됐습니다. 별도 light19 만료/새idle update 불일치는 F2와 G4에 남깁니다. |
| M2 | 2 | PASS | 2 | 현재 RefugeNav와 HidingReturn을 완주하여 비위협 자동은신 금지·HP/표식 조건·실제 입구 접근·동굴/숲/심해 진입을 확인했습니다. native 지형flag를3D HidePoint에 대응하는 명시 범위를 유지합니다. |
| M3 | 2 | PASS | 2 | 현재 NativeRefuge 보고서에서 stage0..6의 threshold 0/200/400/800/1600/2400/3200 이후 첫 tick 복귀를 모두 통과했습니다. 후반 active-poison carry 실패는 M4에 남깁니다. |
| M4 | 2 | PASS | 2 | NativeRefuge12,836조건을 완주했습니다. Area 정확한1native-update와 direct float accumulator를 분리한 뒤 active/delayed poison·HP0·기존carry·pause·독/회복 순서32조합·첫tick복귀후잔여32조합이 통과했습니다. scene114벡터/19distinctcell과 zone 재구축, 별도 HidingReturn의 점유 셀 대기·작은blocker 제거/원래visibility 복구도 완료했습니다. |
| M5 | 2 | PASS | 2 | 현재 AnimalAvoidance 및 RefugeNav/HidingReturn을 완주했습니다. 수면 blocker 준비 후 회피·마주 오는 개체·숲·겹침 분리와 확장바다/은신 도달의 이전 실행 공백을 닫았습니다. |
| G1 | 2 | PASS | 2 | 현재 GunContracts가 12행 카탈로그·원본 수치 검사를 완료한 뒤 GunPlay에서 별도 실패했습니다. 정적 카탈로그 조건 자체는 통과입니다. |
| G2 | 2 | PASS | 2 | 현재 원본 GunContracts와 RopeAudit 마지막 구간의 실제 Fire event46 큐/재발사 거부/마지막 탄약/빈 탄창 재시도 간격이 통과했습니다. |
| G3 | 2 | PASS | 2 | 현재 GunPlay 실패 이전에 class별 정지·60→30경과→누적120 재설정·900상한을 확인했고 독립 NativeGunState도 통과했습니다. 상태별 입력 우선순위 결함은 G4에 남깁니다. |
| G4 | 2 | FAIL | 0 | 새9/14/4 경계와 BombReaction/GunInventory는 이번 실제 검사에서 통과했습니다. 그러나8차 ZIP의 TickFieldEffects가 fieldStun을 이벤트 전에 감소시켜 state17 counter1 우선순위가 원본과 다릅니다. light19 만료 후 새idle update도 미완성입니다. 신규9/14/4의 교차경계4FPS 반복 및17/19 전체행렬은 아직 닫히지 않았습니다. |
| G5 | 2 | UNVERIFIED | 0 | 이번 GunInventory 후반을 완주해 실제 중심+6표본과 겹친 pellet의 개체별event46 중복 방지를 재확인했습니다. 다만 payload byte2 초기화/재사용 의미와10개 시각 슬롯 포화·반환의 원본 근거는 아직 닫히지 않았습니다. |
| G6 | 2 | PASS | 2 | 현재 GunInventory를 끝까지 완주해 NaN/화면밖/HUD/pause 조준 거부·정상/빈탄창 재고와 실제READY 대상의gun 거부를 확인했습니다. 지난160행 timer0 기대와201행 즉시READY 기대는 원본 전이 순서로 교정됐습니다. |
| F1 | 2 | PASS | 2 | 22종 카탈로그·기본 피해·반경/길이 순수규칙과 현재 NativeFieldStates 전체 검사가 통과했습니다. |
| F2 | 2 | FAIL | 0 | 새 NativeFieldEventBoundary가 food final/nonfinal/inactive/fullness/공유source 및 수면clamp를 통과해 이전 bite-before-event 결함을 보완했습니다. 그러나8차 light19 만료tick은 TickLightRest가0으로 감소한 뒤에도 true를 반환하여 새idle update를 실행하지 않습니다. 원본은 그tick에idle update를 실행하므로 접근/휴식 후 흐름이 아직 불일치합니다. |
| F3 | 2 | FAIL | 0 | BombTimeline29개/323,871조건은 mixed Bomb→Rope→Hand까지 완주했습니다. 그러나 FieldStates는 Spark shock→paralysis367행에서 실패해 후반 magnet/wire/trap 검사를 완료하지 못했습니다. 원본state17/19 상태종료 순서 불일치도 남아있어 전체 field 상태 기준은 합격할 수 없습니다. |
| F4 | 2 | PASS | 2 | 현재 BaitWire/DecoyGesture/WireGesture와 전체 BombTimeline29개 시나리오를 통과했습니다. Light4860수명·food/mine/trap 무임의TTL·mine damage후slot유지/cleanup반환·wire교체/재고·decoy두번째touch확정이 실제완료됐습니다. FieldStates의Spark 실패 이후 상태효과 후반은 F3에 남기며, 그 실패를 pool/stock 검사 전체성공으로 표현하지 않습니다. |
| S1 | 1 | PASS | 1 | 원본 raw timer와 같은 명시60Hz scheduler/time-input 기준의 72,066 독립 조건 및 현재 Session47/15를 통과했습니다. 실제 NDS59.826Hz 벽시계 측정과 동일하다고 주장하지 않습니다. |
| S2 | 1 | PASS | 1 | 원본 상수와 실제 달력 순수 클래스366조건 검증. |
| S3 | 2 | PASS | 2 | 원본0x0211A238과 실제 경계·소수분·초과프레임 제한 검증. |
| S4 | 2 | PASS | 2 | 현재 Session15 및 Departure13, Loadout4,667 검사를 통해 준비·진행·종료·pause와 장비 잠금의 기본 계약을 확인했습니다. |
| S5 | 2 | UNVERIFIED | 0 | 현재 archive/session fixture는 통과했지만8차 실제 씬 재입장과 원본save/backup 보호 검사는 없습니다. 이전3차 actualreload를 변경된현재MVID로 승계하지 않습니다. |
| N1 | 1 | PASS | 1 | 128표/1342행 변환과48개 실제 BuildPlan 케이스 확인. |
| N2 | 1 | PASS | 1 | 원본ID0x13포함4096계획에서원본제외종이추가생성되지않음,동일종추가·새개체초기화·상한·roll분기확인. |
| N3 | 1 | PASS | 1 | 원본128표/142종의가중ticket에서추첨한ID가실제개체profile을결정. authored15종가중치를원본확률로주장하는경로를대체. |
| N4 | 1 | PASS | 1 | map*4+season 원본 정적 근거 및4계절 실제 BuildPlan 검사. |
| N5 | 1 | PASS | 1 | 48seed 계획 및 실제 등록 개체수 일치, 겹침 간격 검사. |
| N6 | 1 | PASS | 1 | 원본 포획완료 경로와 현재 일회 생성/손 회수 검증. |
| N7 | 1 | UNVERIFIED | 0 | 원본 일반 사냥 목록 생성 직접호출3곳은 진입 초기화에만 존재. 조사 도구가 간접호출·기존슬롯 종변경/재활성화·전체프레임 실행을 제외하므로 장시간 보충 부재까지 입증되지는 않음. |
| U1 | 1 | PASS | 1 | 현재 Loadout4,667과 EquipmentInput 전체가 통과했습니다. 첫 family 등록, Food/Decoy/Light 공존, 실제 StartHunt와 HUD 선택/잠금을 확인했습니다. |
| U2 | 1 | PASS | 1 | 현재 전체 RopeAudit 및 mixed실제입력에서 HP·표식·끌기·READY 표시와 Hand 경로를 확인했습니다. release/break의 원본 회복상태 누락은 R8에서 별도로 FAIL입니다. |
| U3 | 1 | PASS | 1 | 현재 RopePlay/Hold 및 전체 audit에서 durability0/거리초과/HP0 유지의 실제 원인과 reach/HUD 표시를 통과했습니다. |
| U4 | 1 | PASS | 1 | 현재 Session 및 EquipmentInput 전체에서 시간·날짜·탄약/장비 재고 표시를 확인했습니다. |
| U5 | 1 | PASS | 1 | 현재 InputSystem RopePlay/EquipmentInput/DecoyGesture 및GunInventory후반에서 UI/viewport/유효좌표·touch/mouse·release 소유권을 확인했습니다. NativeTouch success-neighbor의 screen밖fixture는 E3 재검증으로 분리했습니다. |

각 조건의 고정 문구·증거파일·수정요구는 동명JSON에 보존했습니다. 고정 증거 사본과SHA256은 `Hunting_Planner_Iteration_08_Evidence_Index.json`에서 확인할 수 있습니다.

팀장검토진입은 현재 불가합니다. 같은 기준으로 다음 실제 실행을 재평가하며, 미확정 원본과 실행하지 않은 항목에 점수를 부여하지 않습니다.
