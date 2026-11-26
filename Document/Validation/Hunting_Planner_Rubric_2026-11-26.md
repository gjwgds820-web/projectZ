# 기획자 테스트·채점: 반복 1 — 2026-11-26

기획자 / 독립 QA 기록입니다. 사용자에게 완료를 보고하기 위한 문서가 아니라 프로그래머에게 전달하는 수정 기준입니다.

**현재 입증된 충족 점수: 72/100.** PASS 41개, FAIL 3개, 미확인 13개입니다. 팀장 최종 검토 조건을 충족하지 못했습니다.

## 고정 기준

기존 10분야 배점과 전체100점을 유지했습니다. 아래 세부조건은 첫 반복 시작에 고정하며 반복 중 배점을 조정하거나 미확인을 합격으로 바꾸지 않습니다. PASS만 전액 부여하고 FAIL/UNVERIFIED는0점입니다. 모든 조건이 충족되지 않은 항목에 부분점수를 임의로 주지 않습니다.

정의 SHA-256: `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`

| 분야 | 배점 | 충족점 |
| --- | ---: | ---: |
| 빌드·씬·재시작 | 10 | 8 |
| 둘러싸기 입력 | 10 | 10 |
| 로프 계산·실제 적용 | 20 | 20 |
| HP·손·메모리 용량 | 10 | 8 |
| 이동·은신 | 10 | 2 |
| 총 | 12 | 8 |
| 필드 장비 | 8 | 2 |
| 세션·시간·저장 | 8 | 5 |
| 생성 규칙 | 7 | 4 |
| 입력·HUD | 5 | 5 |

## 세부 평가

| ID | 점수 | 판정 | 수용조건 | 근거·미달 이유 |
| --- | ---: | --- | --- | --- |
| B1 | 2/2 | PASS | 런타임 C# 컴파일과 실제 Editor 어셈블리 로드가 오류 없이 완료된다. | 현재 런타임 MVID와 컴파일 성공 기록 확인. |
| B2 | 2/2 | PASS | Editor C# 컴파일과 검증 메뉴 실행이 오류 없이 완료된다. | 현재 Editor MVID에서 통합 14그룹 실행. |
| B3 | 2/2 | PASS | HuntingGround 초기화에서 필수 입력·시계·카탈로그·맵·스포너 참조가 유효하다. | 실제 씬 초기화 및 생성 후 필수 객체 사용 검증. |
| B4 | 0/2 | UNVERIFIED | 정상 종료 후 실제 씬을 재시작하여 새 객체로 정상 출발한다. | 격리 컴포넌트 종료 검사는 있으나 실제 씬 재로드 경로 실행은 아직 없음. |
| B5 | 2/2 | PASS | 필수 데이터/개체 준비 실패를 표시하고 부분 생성 없이 재시도한다. | 잘못된 JSON 및 세 번째 개체 생성 실패 후 재시도 13조건 통과. |
| E1 | 2/2 | PASS | 원본 20슬롯·20틱·5/20픽셀·유휴 재표본·커서 보존 규칙이 일치한다. | 실제 샘플러와 저장 ARM 결과 및 경계 검증. |
| E2 | 2/2 | PASS | 완성/미완성 도형과 중심 계산이 원본 기하 판정과 일치한다. | 1,004 원본 판정 사례와 Unity 반원 거부/원 부착 확인. |
| E3 | 2/2 | PASS | 원본 후보 조회 순서·알림을 보존하고 현재 끌기 대상은 하나만 선택한다. | 원본은 여러 마킹을 허용. 후보 알림/부착 순서와 첫 마킹 재터치/끌기 전환을 검사. |
| E4 | 2/2 | PASS | HP0 후보 처리·마킹 표시·그리기 종료가 원본 상태 규칙과 맞는다. | HP0 후보를 조회에서 제외하지 않으며 실제 부착 거절과 마킹 유지 경로 검증. |
| E5 | 2/2 | PASS | 마킹 대상 놓기·재터치·도구 전환에서 올바른 대상만 다시 잡는다. | 마킹 둘/단일 그립 및 도구 전환·재잡기 실행 통과. |
| R1 | 2/2 | PASS | 로프 등급·단계·등급·HP를 사용하는 초기 피해율 정수식이 원본과 같다. | 360 초기화 사례 일치. |
| R2 | 2/2 | PASS | Q12 피해 누적 잔여값과 단일 4096 차감이 원본과 같다. | 1,800 원본 Step 및 동일 WorldDistance 진입 사례 일치. |
| R3 | 2/2 | PASS | 40/80/160 거리 경계와 프레임 사이 최대 거리 파단이 정확하다. | 원본 경계 및 실제 월드/대각선/소수프레임 파단 검증. |
| R4 | 2/2 | PASS | 등급별 내구도·상태 용량·내구도0 파단이 정확하다. | 등급 초기화 및 고정 당김 292틱 파단 검사. |
| R5 | 2/2 | PASS | 느슨한 줄 회복과 상태 전환이 원본 틱 규칙을 따른다. | 슬랙 회복량과 무피해 구간 검사. |
| R6 | 2/2 | PASS | 강한 당김의 56단위 간격·3단위/틱 이동이 실제 좌표에 반영된다. | 30/60/120/144FPS 실제 이동 분할 확인. 곡면/3D 표현은 별도. |
| R7 | 2/2 | PASS | 버티기·도주 절반 감속·강제이동 충돌과 추가 내구 소모를 구분한다. | 원본 상태 oracle와 실제 taut 도주 감속/끌림 경로 확인. |
| R8 | 2/2 | PASS | 놓기·다시 잡기에서 HP와 내구도를 보존하고 재잡기 잔여상태를 초기화한다. | 마킹·내구도·HP·fractional carry 재잡기 조건 통과. |
| R9 | 2/2 | PASS | 손을 움직이지 않아도 장력 피해·소모·파단이 진행된다. | stationary hold와 더 강한 개체의 장력 손실 실행 통과. |
| R10 | 2/2 | PASS | HP0 이후에도 당김·소모·거리 파단이 유지되고 프레임률에 일관된다. | HP0 fractional motion 및 거리/내구 파단 실제 테스트. |
| H1 | 2/2 | PASS | HP 회복은 5*floor(maxHP/100) 정수식과 원본 간격을 사용한다. | HP100 회복 틱과 HP100미만 정수 결과 테스트. |
| H2 | 2/2 | PASS | HP0 포획 준비 상태가 원본 회복 임계치에서 해제된다. | 3610틱 50HP 준비 해제 경계 검사. |
| H3 | 2/2 | PASS | 손 누르기에서 회수되며 놓기/드래그가 중복 포획을 만들지 않는다. | 실제 손 입력/터치 검사 통과. |
| H4 | 2/2 | PASS | 32/64/96G 선택·출발 잠금·용량 초과 거부가 정확하다. | 출발 후 capacity 변경 차단과 용량 경계 검사. |
| H5 | 0/2 | UNVERIFIED | 개체의 포획 비용이 원본 종별 비용에 대응하는 명시적 데이터에서 로드된다. | 현재는 단계별 대표값 12/14/16/18과 수동 override. 원본 종별 대응 없음. |
| M1 | 0/2 | FAIL | 일반·빠른 자유이동·끌림·도주 상태 선택과 배율/피로 연결이 원본 규칙을 따른다. | 일반0/도주3/끌림2는 연결됐지만 빠른 자유이동1의 상태 전환이 누락됐다. |
| M2 | 0/2 | UNVERIFIED | 경계·동굴·숲·심해 은신의 위협 조건과 진입 상태가 원본과 대응한다. | Unity 경로·숨기기 동작 일부는 확인했으나 원본 타입/상태 조건의 대응이 아직 불완전하다. |
| M3 | 0/2 | UNVERIFIED | 원본 은신 종류별 카운터 초과 첫 틱에 복귀하며 시계·pause에 영향받지 않는다. | 기존 fixture가 제거된 밤 강제수면을 기대해 실패했다. 해당 잘못된 기대를 근거로 현재 타이머 전체를 PASS 처리할 수 없다. |
| M4 | 0/2 | UNVERIFIED | 은신 복귀 위치 선택과 숨은 기간의 HP 갱신이 원본 규칙에 대응한다. | 현재는 진입점 주변 재등장. 원본 타일 재배치·공통 HP 갱신 경로 전체가 확인되지 않음. |
| M5 | 2/2 | PASS | 3D 이동에서 맵 경계 확장·장애물·다른 개체 회피 후 은신까지 도달한다. | 16 시나리오: 누락 hex 모서리, 마주 오는 쌍, 잠든 개체, 숲10개, 기존 겹침 분리 통과. |
| G1 | 2/2 | PASS | 12종 카탈로그와 효과 계열/원본 행 대응이 유지된다. | 원본 0x020C90CC 12행 대응을 정적 확인하고 실제 enum/formula 검사. |
| G2 | 2/2 | PASS | 공유 재발사 카운터·총 교체·빈 탄창까지 원본 31/6/61 호출 간격을 따른다. | 2,987 독립 계약 및 현재 Unity 공유대기/재고 테스트. |
| G3 | 2/2 | PASS | 입력된 반응 클래스에 따른 정지 시간·누적 상한이 원본 계산과 같다. | 현재 함수의 class0..3 계산과 실제 shot stop 통과. 종별 class 배정은 G4 전체상태 대응 조건에서 남김. |
| G4 | 0/2 | UNVERIFIED | 수면·마비·면역과 종별 반응/구속/포획 상태의 효과 수락·취소가 원본과 같다. | 일부 클래스 효과는 검증됐지만 원본 종별 배정·구속 상태 후속 dispatch는 미확인. |
| G5 | 0/2 | UNVERIFIED | 산탄 중심+6표본의 실제 명중·중복 처리·payload와 시각 슬롯 제한이 원본과 같다. | 발사1탄 소모는 통과했으나 payload byte2와 10시각 슬롯 포화 규칙이 미확인. |
| G6 | 2/2 | PASS | 발사/재고0/부적합 조준/UI/종료 상태에서 탄약 소비가 원본 입력 의미와 일관된다. | 정상1발 소비·NaN/화면밖/UI·정지 중 소비 거부, 빈탄창 대기 및 음수 방지 통과. |
| F1 | 2/2 | PASS | 22종 필드 카탈로그·기본 피해·반경/길이 수치가 원본 표와 대응한다. | 1,222 순수규칙 검사와 현재 Unity 상태 효과 실행 확인. |
| F2 | 0/2 | UNVERIFIED | 먹이·빛·디코이의 수락 확률·재검사·최근접 선택·접근·소비 흐름이 원본과 같다. | 확률/반경 일부만 확인. 음식 재검사 주기와 최근접 선택, 접근 상태 연결 미완료. |
| F3 | 0/2 | UNVERIFIED | 폭탄·트랩·와이어의 감지·범위·저항·지연·상태 효과가 원본과 같다. | 피해와 후속 상태 일부는 PASS. 폭발 모양/도화선/구속 상태 일부 미확인. |
| F4 | 0/2 | UNVERIFIED | 설치 금지·개수/교체·재고·수명·소멸 조건이 원본과 같다. | 현재 배치 계약은 통과하나 initialStockPerItem와 itemLifetimeSeconds 등 원본 대응 미확인. |
| S1 | 0/1 | UNVERIFIED | 게임 24시간의 실제 시간 환산이 원본 타이머와 일치한다. | 600초 도움말을 사용하지만 raw400의 하드웨어 환산은 미확인. |
| S2 | 1/1 | PASS | 하루·8일 계절·4계절·연도 경계를 정확히 계산한다. | 원본 상수와 실제 달력 순수 클래스366조건 검증. |
| S3 | 2/2 | PASS | 출발 가능 시각·480분 제한·22시 상한·귀환 시각이 원본 규칙에 맞는다. | 원본0x0211A238과 실제 경계·소수분·초과프레임 제한 검증. |
| S4 | 2/2 | PASS | 준비·진행·종료·pause에서 시계/입력/장비가 일관되게 잠긴다. | 15세션 및13출발복구 조건 실제 컴포넌트에서 통과. |
| S5 | 0/2 | UNVERIFIED | 포획0 포함 저장·복원과 실제 씬 재입장에서 달력/포획이 유지된다. | 실제 파일 archive28조건은 PASS, 새 Scene Awake에서 저장 복원 검증은 남아 있음. |
| N1 | 1/1 | PASS | 지역/계절별 기본 수 128표가 Excel→실제 변환기→런타임에 연결된다. | 128표/1342행 변환과48개 실제 BuildPlan 케이스 확인. |
| N2 | 0/1 | FAIL | 같은 종 추가 분기·상한·원본 제외 종0x13 조건이 실제 생성에서 적용된다. | 순수원본규칙은 검사했지만 실제 어댑터는 원본ID가 없어 모든동물을 추가 가능으로 처리함. |
| N3 | 0/1 | FAIL | 원본 종 ID·후보·가중치 추첨이 실제 런타임 개체 선택에 연결된다. | 현재는 authored 서식지7:3과15종가중치. 원본1342행은 분석자료로만 사용. |
| N4 | 1/1 | PASS | 지역×계절 조건 선택과 출발 확정 날짜가 실제 생성 표를 결정한다. | map*4+season 원본 정적 근거 및4계절 실제 BuildPlan 검사. |
| N5 | 1/1 | PASS | 실제 배치의 기본수/추가수·생성 순서·초기 위치/간격이 계획과 일치한다. | 48seed 계획 및 실제 등록 개체수 일치, 겹침 간격 검사. |
| N6 | 1/1 | PASS | 포획 완료 시 목록에 기록하고 즉시1:1대체 생성하지 않는다. | 원본 포획완료 경로와 현재 일회 생성/손 회수 검증. |
| N7 | 0/1 | UNVERIFIED | 장시간/시간경과·개체 이탈·포획 이후의 보충 여부가 원본 처리와 맞는다. | 즉시1:1없음만 확인. 다른 시간경과 보충 경로 부재까지 입증되지 않음. |
| U1 | 1/1 | PASS | 도구/장비 선택·출발 후 잠금·선택 표시가 실제 입력과 맞는다. | 26개 실제 장비/HUD검사. |
| U2 | 1/1 | PASS | 대상 상태·HP·마킹·끌기·포획 준비 표시가 실제 대상과 맞는다. | pull label/rope marker/ready 상태를 실제 갱신해 검사. |
| U3 | 1/1 | PASS | 내구도와 파단 원인/거리 표시가 계산된 상태를 따라간다. | 내구도0 게이지 및 wear/distance파단 표시 검사. |
| U4 | 1/1 | PASS | 남은 시간·날짜·탄약/장비 재고 표시가 모델과 일치한다. | 실제 세션 시계 및 재고/장비 UI 갱신 검증. |
| U5 | 1/1 | PASS | UI 위 입력/화면밖 입력·월드 입력·터치/마우스 소유권이 충돌하지 않는다. | 실제 InputSystem touch/mouse경로와 UI 차단 회귀통과. |

## 프로그래머 전달사항

### B4 · 빌드·씬·재시작 · 2점

실제 Scene 재로드 또는 동일 운영 Restart 경로를 실행하고 새 Awake/Start/참조/재출발을 검사. 플레이어 저장과 진행을 보호할 것.

근거: `Client/Assets/ProjectZ/MapEdit/Editor/HuntingSessionValidation.cs`, `Document/Validation/Hunting_Parity_Checkpoint_2026-11-26.json`

### H5 · HP·손·메모리 용량 · 2점

원본 종 ID→포획 비용/단계/저항 프로필을 추적·테이블화하고 실제 생성 개체에 연결. 임의 동물 대응을 원본 값으로 주장하지 말 것.

근거: `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingCaptureTarget.cs`, `Document/Research/Hunting_Nds_Evidence_Audit_2026-11-25.md`

### M1 · 이동·은신 · 2점

원본 idle/먹이/사회적 목적지 선택의 mode1 분기와 피로 감소 callback을 추적하고 구현. 무조건20% 빠른 이동으로 대체하지 말 것.

근거: `Document/Research/Nds_Movement_Status_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingWildlifeAgent.cs`

### M2 · 이동·은신 · 2점

원본 은신 종류·지형속성·도주 완료 분기와 3D refuge의 명시적 대응을 정리하고, 비위협/로프상태/도착 전후 경계 테스트 실행.

근거: `Client/Assets/ProjectZ/MapEdit/Editor/WildlifeRefugeValidation.cs`, `Document/Research/Nds_Movement_Status_2026-11-26.md`

### M3 · 이동·은신 · 2점

밤 수면 기대를 개체별 피로 기준으로 바로잡고 1..6 종류의 200/400/800/1600/2400/3200 카운터 경계 및 pause를 실제 실행.

근거: `Client/Assets/ProjectZ/MapEdit/Editor/WildlifeRefugeValidation.cs`, `Document/Research/Nds_Movement_Status_2026-11-26.md`

### M4 · 이동·은신 · 2점

원본 숨김기간 공통 update·복귀 타일 선택을 추적하고 3D 위치선택에 반영. occupied exit와 HP 경계 검증.

근거: `Document/Research/Nds_Movement_Status_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingWildlifeAgent.cs`

### G4 · 총 · 2점

원본 상태별 sleep/stun event dispatch와 종별 저항값을 확인하고 실제 bound/ready/hidden/collected 상태 행렬을 검증.

근거: `Document/Research/Hunting_Gear_Followup_2026-11-26.md`, `Document/Research/Natural_Rest_Integration_2026-11-26.md`

### G5 · 총 · 2점

산탄 payload 세 번째 바이트, 동일 대상 중복 적중, pool 포화 시 피해/탄약 여부를 추적해 실행 테스트로 확인.

근거: `Document/Research/Hunting_Gear_Followup_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingGunKit.cs`

### F2 · 필드 장비 · 2점

원본 먹이 검색·재검사·종류별 섭취/유인 상태를 추적하고 동일 후보/시간으로 production 비교.

근거: `Document/Research/Hunting_Gear_Followup_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingFieldGear.cs`

### F3 · 필드 장비 · 2점

원본 trigger/event 경로 및 지연·범위를 확인하여 이동/숨김/구속 대상 경계에서 실제 효과 검증.

근거: `Document/Research/Hunting_Gear_Followup_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingFieldGear.cs`

### F4 · 필드 장비 · 2점

원본 슬롯/재고/수명/설치 재검사를 추적하여 데이터를 반영. 실패 시 소비·교체 없음과 종료 정리도 함께 검사.

근거: `Document/Research/Hunting_Gear_Followup_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Editor/HuntingFieldGearValidation.cs`

### S1 · 세션·시간·저장 · 1점

원본 time source/tick rate를 추적하여 24시간 소요시간과 실제 Unity dt 환산을 비교.

근거: `Document/Research/Nds_Movement_Status_2026-11-26.md`, `Document/Guides/HuntingCalendar_Spawning_2026-11-26.md`

### S5 · 세션·시간·저장 · 2점

격리된 저장 경로로 실제 Scene 재입장 후 누적분·계절·포획 목록 확인. 손상파일 보호/중복저장 회귀 유지.

근거: `Document/Validation/HuntingArchive_Standalone_Validation.txt`, `Document/Validation/Hunting_Parity_Checkpoint_2026-11-26.json`

### N2 · 생성 규칙 · 1점

실제 종 ID를 유지하는 데이터 경로로 제외종을 처리. 임의 동물을 제외종이라고 지정하지 말 것.

근거: `Document/Guides/HuntingCalendar_Spawning_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/NdsEncounterRules.cs`

### N3 · 생성 규칙 · 1점

원본 ID/가중치 로더→종 추첨→개체 프로필을 연결하고 프리팹 시각표현 매핑과 원본 확률을 분리해 명시.

근거: `Document/Guides/HuntingCalendar_Spawning_2026-11-26.md`, `Client/Assets/ProjectZ/MapEdit/Runtime/HuntingWildlifeSpawner.cs`

### N7 · 생성 규칙 · 1점

원본 필드 controller update의 보충/리젠 경로를 추적하고 장시간 세션에서 생성횟수·목록이 대응하는지 검증.

근거: `Document/Research/HuntingSpawn_Nds_Research.md`, `Document/Research/Hunting_Nds_Evidence_Audit_2026-11-25.md`

## 다음 반복 규칙

1. 프로그래머는 각 미달 ID에 대응하는 소스 변경과 원본 근거를 함께 제출합니다.
2. 기획자는 해당 회귀 검사와 영향을 받는 통합 검사를 현재 어셈블리에서 재실행합니다.
3. 같은 고정 기준으로 다음 반복 보고서를 별도 저장합니다. 이전 점수/실패 기록을 덮어써서 숨기지 않습니다.
4. 95점 이상이고 치명적인 오류가 없을 때만 팀장 독립 검토를 요청합니다.
5. 팀장이 미달을 발견하면 해당 조건을 재개방하고 다음 반복으로 돌아갑니다.

## 판정의 범위

- 원본 전체 게임·육성·진화·전투·그래픽 완성도를 평가하지 않습니다. 이 범위는 11월25일 고정 평가표와 같습니다.
- 종별 포획 비용/반응/출현 확률을 현재 동물에 임의로 대응시킨 뒤 원본과 같다고 점수를 주지 않습니다.
- 저장된 순수 계산 검증, 원본 ARM 제한 실행, 실제 Unity 통합 실행, 실제 씬 재로드·장시간 플레이는 서로 다른 증거입니다.
- `Hunting_Unity_Integration.json`의14개 PASS를100점으로 환산하지 않습니다.
- JSON에는 항목별 근거 파일과 baseline 소스91개 해시를 포함합니다.
