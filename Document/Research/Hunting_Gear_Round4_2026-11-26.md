# 장비 4차 통합 작업 메모 (검증 진행 중)

역할: 프로그래머. 이 문서는 점수/Unity 합격 보고가 아닙니다.

## 현재 저장한 생산 코드

- Food: 원본 61tick 관심/최근접 선택 위에 원본 animation14/24의 frame1 진입 시에만 섭식합니다. 시작 접촉은 소모하지 않으며 25/31 또는 종별31/31, marked31/37 메타를 사용합니다. 마지막 portion의 피로 증가 없음과 fullness 초과값 보존은 Agent에 연결했습니다. 191의 단일 프레임은 bite가 없습니다.
- Bomb: 임의 fuse를 제거하고 NdsBombController의 공유 uint16 counter, 10개 슬롯, particle 종료까지 유지, 53 피해/58 상태/55 Flash 분리를 사용합니다. 단일 일반 254/264/306, Flash258/263의 원본 helper 경계는 독립 실행 근거가 있습니다. 실제 FieldGear 통합 검사는 별도 fixture 실행이 필요합니다.
- Light/Decoy: NdsSupportLureController 사용. Light 낮 설치 가능, 단일 active slot, 입장 nativeMapVariant 스냅샷(0..31짝/홀), 수명4860tick. Decoy preview는 재고 미소비, 두 번째 touch-down 또는181tick에 이동 시작/재고1회 소비, 직선0.5nativepixel/tick, 충돌 cleanup 종료까지 슬롯 유지합니다.
- Field 이벤트: 같은 native tick의 bomb/mine/light/decoy 이벤트는 원본 숫자 우선순위, 동일 숫자는 최초만 적용하도록 통합 중입니다. 범위 검사보다 우선순위 판단이 먼저입니다.
- Gun: pending 특수상태는 매 적중 덮어쓰기. 별도 누적값/남은 타이머를 구분하며60→30경과→새60hit는120tick 재설정, cap900. 일반총은 fast-walk 후속 상태입니다. Spark/Trap 상태는 gun 거부, 양수HP 로프 표식/끌기는 허용, Magnet은 총에 맞으면 ownership 해제합니다.

## 독립 원본/순수 C# 근거

- Nds_Food_Animation_2026-11-26.json, NdsFoodClock_Standalone_Validation.txt
- Nds_Bomb_Controller_2026-11-26.json, NdsBomb_Standalone_Validation.txt
- Nds_Support_Lure_Controller_2026-11-26.md 및 관련 oracle
- Nds_Field_Events_2026-11-26.json (3,780 ARM 실행 사례)
- Nds_Lure_Map_Flag_2026-11-26.json (34개 지도분기 사례)

## 현재 남은 검증/공백

1. 최신 Unity 전체 compile 및 실제 생산 fixture 미실행 상태입니다. 이전 3차 합격 결과로 이번 변경을 합격 처리하지 않습니다.
2. Mine particle 풀 반환을 순수 원본 controller로 추가 연결 중입니다.
3. Gun46과 field broadcast의 공통 actor event queue/tick 경계를 협의 중입니다.
4. Light/Decoy 혼합 flag와 native 상태별 이벤트 허용, food 도중 rope표식 전이의 정확한 종료/재시작을 교차 검토 중입니다.
5. Scatter payload byte2가 원본 미초기화 메모리를 읽는 부분과 시각 슬롯 포화는 아직 원본동일로 주장하지 않습니다.
6. 2D native viewport/좌표를 Unity3D 지면으로 투영하는 부분은 명시적 adapter입니다. 같은 예술/렌더링 결과까지 NDS와 동일하다는 뜻이 아닙니다.


## 4차 최종 sourcefreeze 추가

- Mine 원본 공유10slot FSM을 통합했습니다. damage53 후 슬롯을 유지하고 particle 종료event0에서만 제거합니다. actor/decoy는 armed slot0..9 첫 contact만 trigger합니다.
- Wire는 global session 선택1종을 loadout에서 잠급니다. Normal/Magnet/Spark는 공용 capsule navigation 장벽을 제거하고 실제 Agent 이동 후보에서 native contact를 검사합니다. 접촉 후보는 현재위치에 commit하지 않습니다. Normal은 선에 수직인 이탈방향*32pixel 목표와 FastWalk(도주/HP0예외)를 설정합니다.
- Wire native contact/response는 독립 ARM 실행 및 C#대조가 완료되었습니다. 3D separation diameter를 NCER frame W/H 대신 쓰는 부분은 명시적인 모델 adapter입니다.
- Gun46 및 field53/54/55/56/58은 공통 Actor event slot으로 들어갑니다. Input→Area60Hz Field→Agent 순서이며 높은코드/같은코드최초 정책, 범위판정전우선순위, shotstop 만료와 event동시일 때 만료우선은 별도구간에 연결했습니다.
- Light 마지막pulse는 source소멸만으로취소하지않습니다. active표시만전달하고원본처럼기존목표/휴식을유지하다가idle의TTL/range분기에서해제합니다. 재설치도기존stored anchor를덮지않습니다.
- 기존 FieldStates fixture는생산actor queue dispatch부분만tick별호출하는상태격리검사입니다. 신규BombTimeline/AreaRunner 및실제Wire이동검사는전체Agent/Area실행을별도로검사합니다.
- 4차 중간 managed compile 어셈블리 wqk_zl9x에 대한순수field1393검사는통과했습니다. 이후 Wire/Light 최종변경은반드시재컴파일+Unity전그룹검증해야합니다.
- 최종소유파일해시는 Validation/Hunting_Gear_Round4_SourceFreeze.json에기록했습니다. 현재Unity PASS라고보고하지않습니다.
