# 기획자 테스트·채점 — 반복 2

**현재 입증 점수: 58/100.** 사용자 완료 보고 대상이 아닙니다.

Unity 실행: `2026-11-26T03:44:33.0897305Z`, 런타임 `488c7047-640e-4a43-b292-5462577c17c3`. 17그룹 중13PASS/4FAIL. 실제 씬 재로드20조건은별도PASS입니다.

고정정의SHA256: `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`. 반복1의57조건·100점배점은변경하지않았습니다.

## 점수 변화 설명

실제 재시작/저장복원, 원본 종별비용/추가제외/가중치, 생산 시계 원본대조로9점이새로입증됐습니다. 동시에native RNG·종프로필연결후로프검사가구형fixture에서중단돼이전후반통과를현재버전증거로재사용할수없습니다. 해당조건은생산실패로단정하지않고미확인0점으로돌렸습니다. 동일검증을복구하면기준을바꾸지않고점수를회복합니다.

| 분야 | 충족점 | 배점 |
| --- | ---: | ---: |
| 빌드·씬·재시작 | 10 | 10 |
| 둘러싸기 입력 | 6 | 10 |
| 로프 계산·실제 적용 | 8 | 20 |
| HP·손·메모리 용량 | 4 | 10 |
| 이동·은신 | 2 | 10 |
| 총 | 8 | 12 |
| 필드 장비 | 2 | 8 |
| 세션·시간·저장 | 8 | 8 |
| 생성 규칙 | 6 | 7 |
| 입력·HUD | 4 | 5 |

## 항목별 판정

| ID | 점수 | 판정 | 이유 |
| --- | ---: | --- | --- |
| B1 | 2/2 | PASS | 현재 런타임 MVID와 컴파일 성공 기록 확인. |
| B2 | 2/2 | PASS | 현재 Editor MVID에서 통합 14그룹 실행. |
| B3 | 2/2 | PASS | 실제 씬 초기화 및 생성 후 필수 객체 사용 검증. |
| B4 | 2/2 | PASS | 실제 production Restart 이후 새 Awake에서 준비 복원, 실제 재출발·개체 생성·장비 잠금·재종료까지20조건 통과. |
| B5 | 2/2 | PASS | 잘못된 JSON 및 세 번째 개체 생성 실패 후 재시도 13조건 통과. |
| E1 | 2/2 | PASS | 실제 샘플러와 저장 ARM 결과 및 경계 검증. |
| E2 | 2/2 | PASS | 1,004 원본 판정 사례와 Unity 반원 거부/원 부착 확인. |
| E3 | 0/2 | UNVERIFIED | 재검증 차단: nativeID를옛WildlifeTable에서조회해RopeAudit가후보순서/다중마킹검사전에중단됨. |
| E4 | 0/2 | UNVERIFIED | 재검증 차단: RopePlay가삭제된resistanceRandom mock에서중단되어HP0후보/후반마킹검사를완료하지못함. |
| E5 | 2/2 | PASS | 마킹 둘/단일 그립 및 도구 전환·재잡기 실행 통과. |
| R1 | 2/2 | PASS | 360 초기화 사례 일치. |
| R2 | 2/2 | PASS | 1,800 원본 Step 및 동일 WorldDistance 진입 사례 일치. |
| R3 | 0/2 | UNVERIFIED | 재검증 차단: RopeAudit가거리경계·소수프레임파단검사전에중단됨. 순수원본정수경계는유효하나현재월드적용회귀는미완료. |
| R4 | 0/2 | UNVERIFIED | 재검증 차단: 변경된native RNG연결후실제내구도파단/상태용량경로가mock오류로실행중단. 순수규칙만으로전체항목을대체하지않음. |
| R5 | 2/2 | PASS | 슬랙 회복량과 무피해 구간 검사. |
| R6 | 2/2 | PASS | 30/60/120/144FPS 실제 이동 분할 확인. 곡면/3D 표현은 별도. |
| R7 | 0/2 | UNVERIFIED | 재검증 차단: 강제bracing이이동을막는부분은실행됐으나native RNG버티기발생·추가소모·taut도주감속의현재통합검증이중단됨. |
| R8 | 0/2 | UNVERIFIED | 재검증 차단: 놓기/마킹재잡기부분은통과했으나새RNG/종프로필의내구도·HP·fractional carry보존전체검증이중단됨. |
| R9 | 0/2 | UNVERIFIED | 재검증 차단: StationaryHold가삭제된resistanceRandom필드mock에서중단되어고정손피해·소모·파단을현재버전에서확인하지못함. |
| R10 | 0/2 | UNVERIFIED | 재검증 차단: HP0후의소수프레임당김·소모·거리파단후반검사미도달. |
| H1 | 0/2 | UNVERIFIED | 재검증 차단: 생산Target/Agent의native데이터·RNG가바뀐뒤HP회복후반실행검사미도달. 정수식소스존재를PASS로대체하지않음. |
| H2 | 0/2 | UNVERIFIED | 재검증 차단: 회복3610틱준비해제후반실행검사미도달. |
| H3 | 2/2 | PASS | 실제 손 입력/터치 검사 통과. |
| H4 | 0/2 | UNVERIFIED | 재검증 차단: 출발capacity잠금은PASS이나새종별비용을쓰는실제용량초과·정확히채움검사미도달. |
| H5 | 2/2 | PASS | 142개 원본 종의 ID/메모리비용/단계/반응을 실제 Configure에 적용하고 검사. 원본값은별도 NOAH species 테이블이며15개모델은표현용대체로분리. |
| M1 | 0/2 | UNVERIFIED | 새로밍규칙과native RNG순수검증은추가됐으나 이번17그룹에는새HuntingRoamingValidation이없음. 이후수정중인follow/peer변경을미리PASS처리하지않음. |
| M2 | 0/2 | UNVERIFIED | Unity 경로·숨기기 동작 일부는 확인했으나 원본 타입/상태 조건의 대응이 아직 불완전하다. |
| M3 | 0/2 | UNVERIFIED | Champion단계의3종refuge 실제복귀·pause·야간독립성은통과. 단계0..6 threshold+1 전경계실제Agent검사는새NdsRefugeRuntimeValidation에서실행예정이므로현재전액PASS유보. |
| M4 | 0/2 | UNVERIFIED | 360원본selector대조와기본3D재등장은통과. 현재선택목적지점유시6m내타셀대체가가능하며,독/HP동결새fixture는이번MVID에서실행되지않음. 작은blocker의선택셀대기·해제후동일위치복귀및공통update검사가필요. |
| M5 | 2/2 | PASS | 16 시나리오: 누락 hex 모서리, 마주 오는 쌍, 잠든 개체, 숲10개, 기존 겹침 분리 통과. |
| G1 | 2/2 | PASS | 원본 0x020C90CC 12행 대응을 정적 확인하고 실제 enum/formula 검사. |
| G2 | 2/2 | PASS | 2,987 독립 계약 및 현재 Unity 공유대기/재고 테스트. |
| G3 | 2/2 | PASS | 현재 함수의 class0..3 계산과 실제 shot stop 통과. 종별 class 배정은 G4 전체상태 대응 조건에서 남김. |
| G4 | 0/2 | UNVERIFIED | 일부 클래스 효과는 검증됐지만 원본 종별 배정·구속 상태 후속 dispatch는 미확인. |
| G5 | 0/2 | UNVERIFIED | 발사1탄 소모는 통과했으나 payload byte2와 10시각 슬롯 포화 규칙이 미확인. |
| G6 | 2/2 | PASS | 정상1발 소비·NaN/화면밖/UI·정지 중 소비 거부, 빈탄창 대기 및 음수 방지 통과. |
| F1 | 2/2 | PASS | 1,222 순수규칙 검사와 현재 Unity 상태 효과 실행 확인. |
| F2 | 0/2 | UNVERIFIED | 확률/반경 일부만 확인. 음식 재검사 주기와 최근접 선택, 접근 상태 연결 미완료. |
| F3 | 0/2 | UNVERIFIED | 수치원본근거는늘었으나현재필드효과fixture가native RNG로나오지않는percentile70 seed를찾다중단. 원본검증된경계의실제생산효과검사와상태행렬재실행필요. |
| F4 | 0/2 | UNVERIFIED | 현재 배치 계약은 통과하나 initialStockPerItem와 itemLifetimeSeconds 등 원본 대응 미확인. |
| S1 | 1/1 | PASS | 생산 NdsHuntingClock/Timeline의 prime·호출별정수절삭·carry·hitch를같은명시60Hz scheduler/time-input의원본1230벡터+12000ticktrace에대조해72066조건통과. 실제Unity47/15세션및reload20조건도통과. 실기59.826Hz벽시계일치주장은아님. |
| S2 | 1/1 | PASS | 원본 상수와 실제 달력 순수 클래스366조건 검증. |
| S3 | 2/2 | PASS | 원본0x0211A238과 실제 경계·소수분·초과프레임 제한 검증. |
| S4 | 2/2 | PASS | 15세션 및13출발복구 조건 실제 컴포넌트에서 통과. |
| S5 | 2/2 | PASS | 격리저장에서기존포획이력+빈사냥시간저장을통과하고production실제Scene재로드후복원. 원래archive/backupbyte해시보호확인. |
| N1 | 1/1 | PASS | 128표/1342행 변환과48개 실제 BuildPlan 케이스 확인. |
| N2 | 1/1 | PASS | 원본ID0x13포함4096계획에서원본제외종이추가생성되지않음,동일종추가·새개체초기화·상한·roll분기확인. |
| N3 | 1/1 | PASS | 원본128표/142종의가중ticket에서추첨한ID가실제개체profile을결정. authored15종가중치를원본확률로주장하는경로를대체. |
| N4 | 1/1 | PASS | map*4+season 원본 정적 근거 및4계절 실제 BuildPlan 검사. |
| N5 | 1/1 | PASS | 48seed 계획 및 실제 등록 개체수 일치, 겹침 간격 검사. |
| N6 | 1/1 | PASS | 원본 포획완료 경로와 현재 일회 생성/손 회수 검증. |
| N7 | 0/1 | UNVERIFIED | 즉시1:1없음만 확인. 다른 시간경과 보충 경로 부재까지 입증되지 않음. |
| U1 | 1/1 | PASS | 26개 실제 장비/HUD검사. |
| U2 | 1/1 | PASS | pull label/rope marker/ready 상태를 실제 갱신해 검사. |
| U3 | 0/1 | UNVERIFIED | 재검증 차단: 현재내구도0게이지·파단원인표시검사는RopeAudit중단으로미도달. |
| U4 | 1/1 | PASS | 실제 세션 시계 및 재고/장비 UI 갱신 검증. |
| U5 | 1/1 | PASS | 실제 InputSystem touch/mouse경로와 UI 차단 회귀통과. |

## 다음 수정 전달

1. FieldEffects의도달불가percentile70 fixture를원본raw/RNG경계에맞춰수정하고전체상태효과를재검증합니다.
2. RopePlay/Hold의삭제된resistanceRandom reflection mock을현재native stream API로갱신합니다. 기존원본피해/내구도기대는유지합니다.
3. RopeAudit의nds_013을legacy동물표에서조회하는코드를native프로필조회로갱신합니다. 실제체력/저항/용량검사를유지합니다.
4. 새NativeRoaming, NdsRefugeRuntime 검사를현재어셈블리로실행합니다. M4는작은blocker가선택목적지만점유했을때타셀로대체하지않고대기해야합니다.
5. 원본특수총/산탄, 음식유인, 폭탄·트랩, 설치제한과시간보충의미확인항목은원본근거와현재실행을함께제출합니다.

원래 테스트 결과는 `Hunting_Planner_Iteration_02_*` 사본에 보존했습니다. 다음 반복의 파일 덮어쓰기와 구분합니다.
