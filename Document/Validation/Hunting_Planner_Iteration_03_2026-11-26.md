# 기획자 테스트·채점 — 반복 3

**현재 입증 점수: 78/100.** 사용자 완료 보고 대상이 아닙니다.

Unity: `2026-11-26T04:00:27.0955512Z`, 런타임 `a9e52c92-9d05-40d1-8e95-40613c770f96`. 20그룹 중19PASS/1fixture FAIL. 실제 씬 재로드20조건과60초 실제Update 스모크는 별도PASS.

고정 정의 SHA256: `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`. 57조건·분야별 배점은 변경하지 않았습니다.

## 판정 요약

Unity20그룹 중19PASS/1fixture FAIL. 원인은 재그리기 시작점이 이미 마킹된 다른 동물 hitbox와 겹쳐 정상 retouch/파단한 것으로 추적. 생산 코드가 다른 대상까지 잘못 해제했다고 판정하지 않는다. 단, 중단 후 항목은 실행하지 않았으므로 자동 PASS하지 않는다.
같은 MVID에서 실제 씬 재로드20조건 PASS. 실제60초 Update/LateUpdate 스모크에서15/15개체 이동·Animator 진행,144게임분 경과,오류0. 이 telemetry는 시각 품질/사람의 입력감 검증이 아니다.
F2/F4는 소스와 원본 소비/수명 근거가 직접 불일치하여 FAIL. 3차 새실행이 이전 fixture를 복구했더라도 이 조건을 부분합격으로 계산하지 않는다.
H1/M4는 다중 native tick의 독 처리와 HP 회복 순서가 미완결이다. 이미 통과한 숨김 동결/단일tick 복귀는 보존하되 전체 수용조건 PASS는 보류한다.
고정57조건·10분야·총100점·정의SHA256은 변경하지 않는다. 95미만이므로 팀장 최종 검토 및 사용자 완료 보고 요청을 하지 않는다.

| 분야 | 충족점 | 배점 |
| --- | ---: | ---: |
| 빌드·씬·재시작 | 10 | 10 |
| 둘러싸기 입력 | 10 | 10 |
| 로프 계산·실제 적용 | 14 | 20 |
| HP·손·메모리 용량 | 8 | 10 |
| 이동·은신 | 8 | 10 |
| 총 | 8 | 12 |
| 필드 장비 | 2 | 8 |
| 세션·시간·저장 | 8 | 8 |
| 생성 규칙 | 6 | 7 |
| 입력·HUD | 4 | 5 |

## 항목별 판정

| ID | 점수 | 판정 | 이유 |
| --- | ---: | --- | --- |
| B1 | 2/2 | PASS | 새 런타임 a9e52c92 MVID 로드와 컴파일 성공, 실제 통합 20그룹 및 60초 Update/LateUpdate 실행 확인. |
| B2 | 2/2 | PASS | 새 Editor d449bae1 MVID에서 20개 검증 그룹 실행. 1개 fixture assertion 실패는 별도 조건에 기록. |
| B3 | 2/2 | PASS | 실제 씬 초기화 및 생성 후 필수 객체 사용 검증. |
| B4 | 2/2 | PASS | 동일 MVID 실제 씬 재로드20조건 재실행: 새 Awake 복원 후 실제 재출발·생성·장비 잠금·재종료까지 통과. |
| B5 | 2/2 | PASS | 잘못된 JSON 및 세 번째 개체 생성 실패 후 재시도 13조건 통과. |
| E1 | 2/2 | PASS | 실제 샘플러와 저장 ARM 결과 및 경계 검증. |
| E2 | 2/2 | PASS | 1,004 원본 판정 사례와 Unity 반원 거부/원 부착 확인. |
| E3 | 2/2 | PASS | 실제 audit 앞부분에서 원본 Y후보 순서·다중 마킹·단일 grip·전환을 통과. 후반 marker 실패는 앞선 재그리기 시작점이 다른 마킹 개체 hitbox에 겹쳐 정상 retouch/파단한 fixture 문제로 추적됐다. |
| E4 | 2/2 | PASS | RopePlay61조건 완료: 마킹/첫 제스처 종료, HP0 준비 상태와 후속 포획·재마킹 상태 실행 통과. |
| E5 | 2/2 | PASS | 마킹 둘/단일 그립 및 도구 전환·재잡기 실행 통과. |
| R1 | 2/2 | PASS | 360 초기화 사례 일치. |
| R2 | 2/2 | PASS | 1,800 원본 Step 및 동일 WorldDistance 진입 사례 일치. |
| R3 | 0/2 | UNVERIFIED | 대각160 경계와 입력 stretch-release 파단은 통과했으나 audit 중단 뒤의 120FPS 반 틱 사이 카메라 투영변화→이동 전 파단 검사는 미실행. |
| R4 | 2/2 | PASS | RopePlay61 및 StationaryHold47: 등급 상태용량/장력 소모·호환되지 않는 로프·실제 292번째 tick 내구0 파단과 FPS 내구 일치 통과. |
| R5 | 2/2 | PASS | 슬랙 회복량과 무피해 구간 검사. |
| R6 | 2/2 | PASS | 30/60/120/144FPS 실제 이동 분할 확인. 곡면/3D 표현은 별도. |
| R7 | 0/2 | UNVERIFIED | 실제 강제 bracing 이동 억제·도주 절반 속도·불가 지형 이동 거부는 통과. native RNG가 유발한 bracing 구간과 추가 소모의 결합 대조가 아직 완결되지 않음. |
| R8 | 2/2 | PASS | audit 앞부분에서 재잡기/도구전환/재그리기 시 HP·내구도 유지와 fractional damage 초기화·slack capacity를 모두 통과. |
| R9 | 2/2 | PASS | 고정 손 위치에서 30/60/120/144FPS HP68·내구710이 원본60tick과 일치. 실제 일반 장력292tick 파단도 RopePlay에서 통과. |
| R10 | 0/2 | UNVERIFIED | audit의 HP0 소수 프레임 실제 이동·소모·거리 파단 및 4FPS 연속 강제 당김 부분이 fixture 실패 이후라 미실행. |
| H1 | 0/2 | UNVERIFIED | RopePlay에서 정수회복과 360/361tick 경계는 통과. 그러나 Agent는 poison.Advance(elapsed)를 일괄 실행한 뒤 Recover(elapsed)를 호출하므로 30FPS에서 독 만료/활성화와 회복 경계가 겹칠 때 원본 순서를 보장하지 못함. |
| H2 | 2/2 | PASS | 실제 HP0의 첫361tick 회복에서도 준비 상태 유지, 50HP 임계치가 되는3610tick에서 해제 확인. |
| H3 | 2/2 | PASS | 실제 손 입력/터치 검사 통과. |
| H4 | 2/2 | PASS | 실제 native 종별 비용을 쓰는 새 버전에서 용량 부족 시 기존 포획/개체 유지, 정확히 채우는 Hand 수집·등록해제·중복금지 통과. 출발 용량 잠금도 통과. |
| H5 | 2/2 | PASS | 142개 원본 종의 ID/메모리비용/단계/반응을 실제 Configure에 적용하고 검사. 원본값은별도 NOAH species 테이블이며15개모델은표현용대체로분리. |
| M1 | 2/2 | PASS | 원본 seeded idle/slow-fast/목표·피로·배고픔 속도·동일속성 social follow와 실제 safe-gap 접근·포획 시 peer 해제를 새 Unity Roaming fixture에서 통과. 사회 경로는 명시된3D 회피 표현 범위. |
| M2 | 2/2 | PASS | 원본 escape handler의 양수HP·포획표식 허용·경계/특수지형 조건을 명시된3D HidePoint에 대응. 실제 Cave/Forest/DeepSea에서 비위협 자동은신 금지·입구부터 이동 후 은신·bound 양수HP 탈출을 통과. |
| M3 | 2/2 | PASS | 실제 Agent 단계0..6의0/200/400/800/1600/2400/3200 threshold 이후 첫 tick 복귀와 pause·시계독립 검증 통과. |
| M4 | 0/2 | UNVERIFIED | 실제11819조건에서114개 씬 매핑·19셀·중복/비활성 필터·HP0/활성독/지연독 숨김동결·복귀 다음tick 재개 통과. 작은 blocker 점유 대기 및 동일셀 복귀도 통과. 다만 복귀 직후 여러 native tick의 독/회복 순서 문제는 미해결. |
| M5 | 2/2 | PASS | 16 시나리오: 누락 hex 모서리, 마주 오는 쌍, 잠든 개체, 숲10개, 기존 겹침 분리 통과. |
| G1 | 2/2 | PASS | 원본 0x020C90CC 12행 대응을 정적 확인하고 실제 enum/formula 검사. |
| G2 | 2/2 | PASS | 2,987 독립 계약 및 현재 Unity 공유대기/재고 테스트. |
| G3 | 2/2 | PASS | 현재 함수의 class0..3 계산과 실제 shot stop 통과. 종별 class 배정은 G4 전체상태 대응 조건에서 남김. |
| G4 | 0/2 | UNVERIFIED | 142종 반응 및 현재 수면/마비 기본 효과는 통과. Round3 제출 문서가 반복 피격 follow-up 대체와 일부 bound/포획 상태의 결합 dispatch를 여전히 미확인으로 명시. |
| G5 | 0/2 | UNVERIFIED | 실제 겹치는 산탄 표본에 대한 개체별 중복event46 억제는 통과. payload byte2 전달·미초기화 의미와10개 시각 슬롯 포화/반환 규칙은 원본 근거 미완성. |
| G6 | 2/2 | PASS | 정상1발 소비·NaN/화면밖/UI·정지 중 소비 거부, 빈탄창 대기 및 음수 방지 통과. |
| F1 | 2/2 | PASS | 1,222 순수규칙 검사와 현재 Unity 상태 효과 실행 확인. |
| F2 | 0/2 | FAIL | 현재 음식은0.25초 pulse 소비. 원본 animation14의 첫25/31tick·반복56/62tick 및 marked animation24 예외와 불일치가 확인됨. Light/decoy pulse도 원본 흐름 미반영. |
| F3 | 0/2 | UNVERIFIED | 현재 실제 필드효과는 mine strict rectangle/2update AoE·trap 중심이동/양수HP Hand·magnet wire유지·spark30tick 후 stun을 통과. 폭탄 공용 카운터·동시 슬롯 순서·Flash fade/풀 반환은 미확인. |
| F4 | 0/2 | FAIL | 2wire→세 번째 시작 시 오래된 줄 제거·취소 후 미복구·재고 검사는 실제 PASS. 그러나 light/decoy가 공통60초 TTL을 유지하여 원본 light4860업데이트 및 decoy 충돌 후 animation 종료와 불일치. |
| S1 | 1/1 | PASS | 생산 NdsHuntingClock/Timeline의 prime·호출별정수절삭·carry·hitch를같은명시60Hz scheduler/time-input의원본1230벡터+12000ticktrace에대조해72066조건통과. 실제Unity47/15세션및reload20조건도통과. 실기59.826Hz벽시계일치주장은아님. |
| S2 | 1/1 | PASS | 원본 상수와 실제 달력 순수 클래스366조건 검증. |
| S3 | 2/2 | PASS | 원본0x0211A238과 실제 경계·소수분·초과프레임 제한 검증. |
| S4 | 2/2 | PASS | 15세션 및13출발복구 조건 실제 컴포넌트에서 통과. |
| S5 | 2/2 | PASS | 동일 MVID 실제 재로드20조건: 기존포획 이력+빈사냥 시간저장·새씬 복원·재출발·원본 archive/backup byte해시 보존 모두 통과. |
| N1 | 1/1 | PASS | 128표/1342행 변환과48개 실제 BuildPlan 케이스 확인. |
| N2 | 1/1 | PASS | 원본ID0x13포함4096계획에서원본제외종이추가생성되지않음,동일종추가·새개체초기화·상한·roll분기확인. |
| N3 | 1/1 | PASS | 원본128표/142종의가중ticket에서추첨한ID가실제개체profile을결정. authored15종가중치를원본확률로주장하는경로를대체. |
| N4 | 1/1 | PASS | map*4+season 원본 정적 근거 및4계절 실제 BuildPlan 검사. |
| N5 | 1/1 | PASS | 48seed 계획 및 실제 등록 개체수 일치, 겹침 간격 검사. |
| N6 | 1/1 | PASS | 원본 포획완료 경로와 현재 일회 생성/손 회수 검증. |
| N7 | 0/1 | UNVERIFIED | 원본 일반 사냥 목록 생성 직접호출3곳은 진입 초기화에만 존재. 조사 도구가 간접호출·기존슬롯 종변경/재활성화·전체프레임 실행을 제외하므로 장시간 보충 부재까지 입증되지는 않음. |
| U1 | 1/1 | PASS | 26개 실제 장비/HUD검사. |
| U2 | 1/1 | PASS | pull label/rope marker/ready 상태를 실제 갱신해 검사. |
| U3 | 0/1 | UNVERIFIED | 내구0 파단원인 HUD·빈 게이지·거리 파단 실측표시는 audit의 중단 뒤에 있어 현재 MVID에서 미실행. |
| U4 | 1/1 | PASS | 실제 세션 시계 및 재고/장비 UI 갱신 검증. |
| U5 | 1/1 | PASS | 실제 InputSystem touch/mouse경로와 UI 차단 회귀통과. |

## 프로그래머에게 전달할 4차 수정·검증 요구

- **R3**: 동일 폐곡선의 시작점만 빈 hitpoint로 순환해 fixture를 수정하고 159.5→160.4 반 틱 경계 및 이동 전 파단을 포함한 audit 전체를 재실행하십시오.
- **R7**: 실제 native RNG로 brace가 발생하는 알려진 seed/stream 상태를 사용하고 brace 경계 전후 이동량·추가 소모를 원본 tick trace와 대조하십시오.
- **R10**: fixture 수정 후 HP0 상태 당김·소모·과신장 파단과 30/60/120/144FPS 이동량 전체를 재실행하십시오.
- **H1**: 공통 상태를 native tick마다 순서대로 진행하고 독 만료·활성화와 361tick 회복이 같은 30FPS 프레임에 들어오는 앞/뒤 tick 조합을 60/120/144FPS 결과와 대조하십시오.
- **M4**: H1 공통tick 수정 후 숨김→복귀→독 만료/활성화→회복의 결합 경계를 다중FPS로 대조하고 기존11819조건과 작은 blocker 회귀를 재실행하십시오.
- **G4**: 원본 상태별 event46 수락/후속 덮어쓰기/취소를 normal·sleep·stun·rope bound·HP0·trap approaching/ready·hidden 행렬로 기록하고 실제 ApplyHit/Fire를 연속 호출해 대조하십시오.
- **G5**: 산탄 생성자와 dispatcher byte2의 실제 초기 메모리/재사용 경로 및10시각 슬롯 고갈 시 gameplay hit 보존 여부를 조사하고 실제 발사 입력으로 검사하십시오.
- **F2**: 원본 종별 animation14/24 소비 phase·1회 latch·부분량·중단/재접근을 연결하고 light event56의26..35 및 decoy event54의56..65 업데이트 흐름을 원본 주소와 실제 경계검사로 제출하십시오.
- **F3**: 공용 폭탄controller의 슬롯 순서·첫/경계 tick·다중 동시발동·Flash fade와 효과/슬롯 종료를 원본 실행과 실제 Unity에서 대조하십시오. 통과한 mine/trap/wire 회귀도 유지하십시오.
- **F4**: light/decoy 공통TTL을 원본 각 수명·이동·충돌·애니메이션 종료로 교체하고 설치슬롯·재고·상태종료·씬정리 경계를 실제 입력으로 검증하십시오.
- **N7**: 일반 사냥에서 시간대 전환·개체 이탈·포획 후 긴 경과의 원본 실행추적 또는 기존 개체 슬롯 재사용 경로까지 정적 증명을 확보하십시오.
- **U3**: 수정 fixture에서 내구0/거리 파단 각각의 status 문구와 gauge/도달거리 표시를 검사하십시오.

세부 근거 경로와 snapshot SHA256은 같은 이름의 JSON 및 `Hunting_Planner_Iteration_03_Evidence_Index.json`에 기록했습니다.
