# 기획자 테스트·채점 — 반복 5

**현재 입증 점수: 83/100.** 사용자 완료 보고 대상이 아닙니다.

Unity: `2026-11-26T04:51:39.2187487Z` / runtime `53b012c8-74a1-42ce-b3f1-1810b401191e` / editor `cd217d5c-5db0-49b0-8cbd-08ba320c67c7`.26그룹21PASS/5FAIL.

고정 정의 SHA256: `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`.57조건·분야별배점변경없음.

## 판정 근거

- 4차는Editor internal접근compile오류로중단됐고Unity점수를매기지않았다. 실패기록보존후5차두어셈블리compilePASS와새MVID26그룹을평가했다.
- 5차Unity26그룹21PASS/5FAIL. 실패개수는item점수가아니다. 각검사가실제도달한부분과후반미실행을분리한다.
- 확정fixture문제4개: Refuge는정상복귀후잔여시간피로증가를불변이라고기대; Bomb은원본폭발이정상해제하는wirehold로위치고정; RopeAudit는queuedFire의즉시효과를기대; EquipmentInput은동일tool메뉴double-toggle. 이들을생산결함으로허위계산하지않으며미실행조건은합격으로간주하지않는다. NormalWire목표/상태실패는현재원인미확정.
- 새원본발견state15폭발후반응중event46거부의생산누락은실제불일치라G4/F3를FAIL로기록한다. 단기반응state6/7대응도미확인이다.
- R3/R7/R10/H1/U3의새실제근거로9점을확보하고,현재MVID실제재로드미실행으로B4/S5의4점을보류하여3차78→5차83점이다.
- 현재버전의60초live smoke와실제SceneReload는미실행이다.3차60초성공을새native60Hzrunner/장비등록버전성공으로재사용하지않는다.
- 57조건·10분야·100점·고정definition hash는변경하지않았다.95미만이며팀장최종검토/사용자완료보고를요청하지않는다.

| 분야 | 충족점 | 배점 |
| --- | ---: | ---: |
| 빌드·씬·재시작 | 8 | 10 |
| 둘러싸기 입력 | 10 | 10 |
| 로프 계산·실제 적용 | 20 | 20 |
| HP·손·메모리 용량 | 10 | 10 |
| 이동·은신 | 8 | 10 |
| 총 | 8 | 12 |
| 필드 장비 | 2 | 8 |
| 세션·시간·저장 | 6 | 8 |
| 생성 규칙 | 6 | 7 |
| 입력·HUD | 5 | 5 |

## 항목별 판정

| ID | 점수 | 판정 | 이유 |
| --- | ---: | --- | --- |
| B1 | 2/2 | PASS | Runtime53b012c8 실제로드 및5차 managed compile 성공. 26그룹 실행 확인. |
| B2 | 2/2 | PASS | Editorcd217d5c 실제로드 및5차 컴파일 성공. 4차 internal 접근 compile실패는 별도이력으로보존하며5차 실행결과로대체. |
| B3 | 2/2 | PASS | 실제 씬 초기화 및 생성 후 필수 객체 사용 검증. |
| B4 | 0/2 | UNVERIFIED | 3차 실제Reload20검사는이전MVID. 5차는Area60Hzrunner·장비family등록·종료정리가변경됐으며현MVID의실제씬Restart→새출발은아직미실행. |
| B5 | 2/2 | PASS | 잘못된 JSON 및 세 번째 개체 생성 실패 후 재시도 13조건 통과. |
| E1 | 2/2 | PASS | 실제 샘플러와 저장 ARM 결과 및 경계 검증. |
| E2 | 2/2 | PASS | 1,004 원본 판정 사례와 Unity 반원 거부/원 부착 확인. |
| E3 | 2/2 | PASS | 실제 audit 앞부분에서 원본 Y후보 순서·다중 마킹·단일 grip·전환을 통과. 후반 marker 실패는 앞선 재그리기 시작점이 다른 마킹 개체 hitbox에 겹쳐 정상 retouch/파단한 fixture 문제로 추적됐다. |
| E4 | 2/2 | PASS | RopePlay61조건 완료: 마킹/첫 제스처 종료, HP0 준비 상태와 후속 포획·재마킹 상태 실행 통과. |
| E5 | 2/2 | PASS | 마킹 둘/단일 그립 및 도구 전환·재잡기 실행 통과. |
| R1 | 2/2 | PASS | 360 초기화 사례 일치. |
| R2 | 2/2 | PASS | 1,800 원본 Step 및 동일 WorldDistance 진입 사례 일치. |
| R3 | 2/2 | PASS | 5차audit가대각160경계,빠른stretch-release,159.5→160.4 반tick투영변화와강제이동전과신장파단까지모두통과. |
| R4 | 2/2 | PASS | RopePlay61 및 StationaryHold47: 등급 상태용량/장력 소모·호환되지 않는 로프·실제 292번째 tick 내구0 파단과 FPS 내구 일치 통과. |
| R5 | 2/2 | PASS | 슬랙 회복량과 무피해 구간 검사. |
| R6 | 2/2 | PASS | 30/60/120/144FPS 실제 이동 분할 확인. 곡면/3D 표현은 별도. |
| R7 | 2/2 | PASS | 실제nativeSeed6종3600frame와실제loop→retouch70frame을검사. brace53tick에서추가wear1·강제이동정지·다음unbraced3px재개및실제flee절반,총15013조건PASS. |
| R8 | 2/2 | PASS | audit 앞부분에서 재잡기/도구전환/재그리기 시 HP·내구도 유지와 fractional damage 초기화·slack capacity를 모두 통과. |
| R9 | 2/2 | PASS | 고정 손 위치에서 30/60/120/144FPS HP68·내구710이 원본60tick과 일치. 실제 일반 장력292tick 파단도 RopePlay에서 통과. |
| R10 | 2/2 | PASS | 5차audit후반에서30/60/120/144FPS연속강제이동,HP0소수frame당김·내구소모유지·과신장파단을통과. 마지막gun assertion실패이전에실행된범위만인정. |
| H1 | 2/2 | PASS | RopePlay정수회복/360·361경계에더해독시작/만료×회복첫/둘째tick×독첫/둘째tick×4FPS32조합을실제Agent에서통과. HP720/770원본순서를보존. |
| H2 | 2/2 | PASS | 실제 HP0의 첫361tick 회복에서도 준비 상태 유지, 50HP 임계치가 되는3610tick에서 해제 확인. |
| H3 | 2/2 | PASS | 실제 손 입력/터치 검사 통과. |
| H4 | 2/2 | PASS | 실제 native 종별 비용을 쓰는 새 버전에서 용량 부족 시 기존 포획/개체 유지, 정확히 채우는 Hand 수집·등록해제·중복금지 통과. 출발 용량 잠금도 통과. |
| H5 | 2/2 | PASS | 142개 원본 종의 ID/메모리비용/단계/반응을 실제 Configure에 적용하고 검사. 원본값은별도 NOAH species 테이블이며15개모델은표현용대체로분리. |
| M1 | 2/2 | PASS | 원본 seeded idle/slow-fast/목표·피로·배고픔 속도·동일속성 social follow와 실제 safe-gap 접근·포획 시 peer 해제를 새 Unity Roaming fixture에서 통과. 사회 경로는 명시된3D 회피 표현 범위. |
| M2 | 2/2 | PASS | 원본 escape handler의 양수HP·포획표식 허용·경계/특수지형 조건을 명시된3D HidePoint에 대응. 실제 Cave/Forest/DeepSea에서 비위협 자동은신 금지·입구부터 이동 후 은신·bound 양수HP 탈출을 통과. |
| M3 | 2/2 | PASS | 실제 Agent 단계0..6의0/200/400/800/1600/2400/3200 threshold 이후 첫 tick 복귀와 pause·시계독립 검증 통과. |
| M4 | 0/2 | UNVERIFIED | 새12836조건에서독/회복32조합·숨김첫tick복귀후남은commonupdate32조합·기존carry·HP0/readiness/독/scene114매핑을통과. 그러나기존3서식지fixture가복귀초과시간의정상피로증가를잘못거부해작은blocker/원래visibility복구후반을현재버전에서완주하지못함. |
| M5 | 2/2 | PASS | 16 시나리오: 누락 hex 모서리, 마주 오는 쌍, 잠든 개체, 숲10개, 기존 겹침 분리 통과. |
| G1 | 2/2 | PASS | 원본 0x020C90CC 12행 대응을 정적 확인하고 실제 enum/formula 검사. |
| G2 | 2/2 | PASS | 2,987 독립 계약 및 현재 Unity 공유대기/재고 테스트. |
| G3 | 2/2 | PASS | 현재 함수의 class0..3 계산과 실제 shot stop 통과. 종별 class 배정은 G4 전체상태 대응 조건에서 남김. |
| G4 | 0/2 | FAIL | 새NativeGunState의종별클래스·반복stop120reset·후속대체·상태허용·same-tickexpiry우선은실제PASS. 하지만원본state15(bomb reaction)는event46을거부하는데현재Agent/ApplyHit에는이상태잠금이없음. 담당도입력수락불일치라고확정. state6/7단기반응대응도미확인. |
| G5 | 0/2 | UNVERIFIED | 실제 겹치는 산탄 표본에 대한 개체별 중복event46 억제는 통과. payload byte2 전달·미초기화 의미와10개 시각 슬롯 포화/반환 규칙은 원본 근거 미완성. |
| G6 | 2/2 | PASS | 정상1발 소비·NaN/화면밖/UI·정지 중 소비 거부, 빈탄창 대기 및 음수 방지 통과. |
| F1 | 2/2 | PASS | 1,222 순수규칙 검사와 현재 Unity 상태 효과 실행 확인. |
| F2 | 0/2 | UNVERIFIED | 기존0.25초음식pulse불일치는제거됐고새NativeFoodAnimation실제검사가통과. 지속light/decoy와계열별controller도구현됐으나원본actor↔renderer호출순서에따른첫game-update bite는문서상미확인. 전체상태/우선순위/이탈후재접근을부분helper검사만으로대체하지않음. |
| F3 | 0/2 | FAIL | 원본state15폭발후반응/입력잠금이생산에서누락되어폭탄상태효과가불일치. 별도로FieldEffects의NormalWire32pixel후퇴목표/FastWalk assertion이실패했고원인미확정. BombTimeline은정상폭발이Magnet hold를해제해fixture개체가이동하면서중단되어완주하지못함. |
| F4 | 0/2 | UNVERIFIED | 기존light/decoy60초TTL및mine즉시반환불일치는전용원본controller로교체됨. 실제decoy2touch/재고와wire교체/재고,loadout첫family는PASS. 하지만BombTimeline이첫30FPS258tick에서중단돼공유pool전체반환·동시슬롯·상태종료까지현생산에서완주하지못함. |
| S1 | 1/1 | PASS | 생산 NdsHuntingClock/Timeline의 prime·호출별정수절삭·carry·hitch를같은명시60Hz scheduler/time-input의원본1230벡터+12000ticktrace에대조해72066조건통과. 실제Unity47/15세션및reload20조건도통과. 실기59.826Hz벽시계일치주장은아님. |
| S2 | 1/1 | PASS | 원본 상수와 실제 달력 순수 클래스366조건 검증. |
| S3 | 2/2 | PASS | 원본0x0211A238과 실제 경계·소수분·초과프레임 제한 검증. |
| S4 | 2/2 | PASS | 15세션 및13출발복구 조건 실제 컴포넌트에서 통과. |
| S5 | 0/2 | UNVERIFIED | 5차Sessionclock/archive및scene상태검사는PASS지만원본archive/backupbyte해시보호·기존포획/빈사냥저장→실제SceneReload복원은변경된현재MVID로미실행. |
| N1 | 1/1 | PASS | 128표/1342행 변환과48개 실제 BuildPlan 케이스 확인. |
| N2 | 1/1 | PASS | 원본ID0x13포함4096계획에서원본제외종이추가생성되지않음,동일종추가·새개체초기화·상한·roll분기확인. |
| N3 | 1/1 | PASS | 원본128표/142종의가중ticket에서추첨한ID가실제개체profile을결정. authored15종가중치를원본확률로주장하는경로를대체. |
| N4 | 1/1 | PASS | map*4+season 원본 정적 근거 및4계절 실제 BuildPlan 검사. |
| N5 | 1/1 | PASS | 48seed 계획 및 실제 등록 개체수 일치, 겹침 간격 검사. |
| N6 | 1/1 | PASS | 원본 포획완료 경로와 현재 일회 생성/손 회수 검증. |
| N7 | 0/1 | UNVERIFIED | 원본 일반 사냥 목록 생성 직접호출3곳은 진입 초기화에만 존재. 조사 도구가 간접호출·기존슬롯 종변경/재활성화·전체프레임 실행을 제외하므로 장시간 보충 부재까지 입증되지는 않음. |
| U1 | 1/1 | PASS | 새Loadout4667조건에서원본2304gate/30getter·실제StartHunt·첫Rope/Gun·Bait내Food/Decoy/Light공존과실제HUD선택/표시를통과. 기존EquipmentInput실패는동일tool버튼으로열린메뉴를EquipmentChoice로다시닫은fixture double-toggle로확정되어생산선택오류로판정하지않음. |
| U2 | 1/1 | PASS | pull label/rope marker/ready 상태를 실제 갱신해 검사. |
| U3 | 1/1 | PASS | 5차audit에서내구0문구·빈게이지·HP0READY와함께거리파단원인/실측reach표시까지실제HUD검사를통과. 마지막gun즉시기대실패이전완료범위. |
| U4 | 1/1 | PASS | 실제 세션 시계 및 재고/장비 UI 갱신 검증. |
| U5 | 1/1 | PASS | 실제 InputSystem touch/mouse경로와 UI 차단 회귀통과. |

## 프로그래머 수정·재검증 요구

- **B4**: 현재동결버전으로실제SceneReload20검사를재실행하여새Awake·장비준비·출발생성/잠금·종료/재시작을확인하십시오.
- **M4**: 원본deadline까지동결,그뒤3native tick피로+3으로fixture를교정하고Cave/Forest/DeepSea의점유셀대기→동일셀재등장·원래renderer/colliderflags·disable정리까지재실행하십시오.
- **G4**: 원본0x02115B18..5E70의state15반동/저항별대기와gun거부·event53재진입을구현하고실제폭발→gun재입력을검증하십시오. state6/7의event46거부가어떤생산상태에해당하는지도원본근거로닫아야합니다.
- **G5**: 산탄 생성자와 dispatcher byte2의 실제 초기 메모리/재사용 경로 및10시각 슬롯 고갈 시 gameplay hit 보존 여부를 조사하고 실제 발사 입력으로 검사하십시오.
- **F2**: 원본음식첫bite scheduler연결을명확히하고native관심→최근접→접근→섭식/최종portion→중단/재진입전체를검증하십시오. light/decoy독립flag·저장anchor·state별수락·정지/소멸·재설치후기존목표보존도실제경계결과로제출하십시오.
- **F3**: state15원본상태를보완하고NormalWire실패의목표/Q12/모드/현위치증거를분리해원인을수정하십시오. Bombfixture는원본이해제하는hold로대상위치를고정하지말고상태전이가정상임을검사하며각controller사례를완주하십시오.
- **F4**: 5차controller규칙을유지하며fixture중단을교정하고10slot포화→피해후점유→정확한반환/재설치,동시/간격bomb·mine,light4860·decoy141cleanup·종료시전체정리와재고무중복을실제runner에서검증하십시오.
- **S5**: 새MVID에서실제Reload20조건을재실행하여기존포획ID/비용/종보존·빈사냥시간·새출발·원본main/backup해시보호를확인하십시오.
- **N7**: 일반 사냥에서 시간대 전환·개체 이탈·포획 후 긴 경과의 원본 실행추적 또는 기존 개체 슬롯 재사용 경로까지 정적 증명을 확보하십시오.

세부근거와SHA256은동일이름JSON 및`Hunting_Planner_Iteration_05_Evidence_Index.json`에보존했습니다.6차source변경은이번점수에반영하지않았습니다.
