# ProjectZ 사냥·포획 작업 현황

2026년 11월 28일 기준, `HuntingGround`에서 장비 준비 → 사냥 → 손으로 회수 → 귀환·저장 → 재출발까지 연결되어 있다. 사냥 코드의 마지막 커밋은 `ecd6a9b`다. 현재 `main`은 `42aefbd`이며 이 마지막 커밋은 참조용 NDS 파일을 추가했다.

11월 26일 14차 검증에서 **NDS 사냥·포획 대응 기준 57개 중 55개 통과, 2개 미검증, 97/100점**으로 1차 승인을 받았다. 11월 28일에는 검증 당시의 파일 130개를 현재 작업본과 대조했다. 92개는 바이트까지 같고 38개는 줄바꿈만 달랐다. [14차 검토 보고서](Validation/Hunting_TeamLead_Review_2026-11-26.md) · [검증 대상 파일 목록](Validation/Hunting_Iteration14_Source_Manifest.json)

## 현재 플레이 흐름

| 구간 | 현재 동작 |
| --- | --- |
| 출발 준비 | 출발 시각, 장비 최대 5개, 포획 용량 32·64·96G를 고른다. 같은 계열에서 다른 종류를 고르면 해당 슬롯이 교체된다. 출발하면 구성이 잠기며 손과 이동은 항상 사용할 수 있다. |
| 로프 | 12종. 동물을 둘러 그리고 손을 뗀 뒤, 표식이 생긴 동물을 다시 터치해 당긴다. 주변 개체도 거리와 상태에 따라 반응한다. 대상과 손끝 사이의 3D 거리가 약 0.75칸부터 장력이 걸리고, 1.5칸부터 강하게 당긴다. 3칸(약 5.20 Unity 단위)을 초과하거나 내구도가 0이 되면 끊긴다. |
| 내구도와 회수 | 느슨하게 유지하면 내구도가 회복된다. 당기던 손을 놓아 로프가 대기 상태로 돌아가면 내구도가 최대로 복구된다. HP와 손으로 회수 가능한 `READY` 상태를 별도로 판정한다. 손으로 회수할 때 종별 용량을 차감하며, 용량이 부족하면 대상이 현장에 남는다. |
| 총 | 핸드 건·래피드 건·슬립 라이플·스턴 라이플·샷 건·스턴 샷에 α·β가 있어 총 12종이다. 탄약 0발에서는 발사할 수 없다. 피격 정지 시 몸을 눕히는 상태를 쓰며 애니메이션 설정은 `Lay`를 우선하고 해당 클립이 없으면 `Sit`를 쓴다. 피격 정지·수면·기절에 해제 처리가 있다. |
| 먹이·설치 장비 | 먹이 4종, 이동 미끼 2종, 야간 조명 2종, 폭탄류 4종, 지뢰 2종, 포획 덫 2종, 와이어 6종으로 총 22종이다. 와이어는 첫 탭으로 시작점을 정하고 미리보기를 보면서 두 번째 탭으로 끝점을 확정한다. |
| 동물·도주 지역 | 배회, 주변 동물과 장애물 회피, 위협 반응, 은신처로 이동, 숨기, 복귀가 연결되어 있다. 씬에 등록된 은신 구역은 19곳이며 그중 숲이 10곳이다. |
| 시간·HUD·귀환 | 승인된 A안 하단 도구대와 낮·밤 색상, 시간·포획 용량·탄약·내구도 표시가 적용되어 있다. 달력은 계절당 8일이며 사냥은 출발 후 최대 게임 시간 8시간, 당일 22시까지다. 자진 귀환이나 시간 만료 후 결과를 보여주고 달력과 포획 기록을 저장한다. |

[로프와 장비 선택](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingRopeCapture.cs) · [로프 판정식](../Client/Assets/ProjectZ/MapEdit/Runtime/NdsRopeRules.cs) · [총](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingGunKit.cs) · [필드 장비](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingFieldGear.cs) · [HUD 시안](Design/ProjectZ_Hunting_HUD.png) · [사냥 세션과 저장](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingSession.cs)

## 몬스터 엑셀과 실제 적용 범위

세 통합문서의 게임 데이터 시트를 변환본과 행·열·값 기준으로 비교하고, 변환본과 Unity에서 읽는 JSON도 대조했다. 데이터 값 차이는 0건이었다.

| 원본 | 확인한 데이터 | 현재 게임에서의 역할 |
| --- | --- | --- |
| [NOAH_HuntingSpecies.xlsx](../DataTable/Excel/NOAH_HuntingSpecies.xlsx) | 원본 출현 종 ID 142개 | 종별 HP, 속도, 성장 단계, 로프·장비 저항, 포획 용량, 대응 3D 모델 키 |
| [NOAH_HuntingEncounter.xlsx](../DataTable/Excel/NOAH_HuntingEncounter.xlsx) | 맵 변형 32개 × 계절 4개로 구성한 출현표 128개, 출현 항목 1,342행 | 출발할 지역·계절의 기본 생성 수와 종별 추첨 가중치. 현재 사냥터의 봄·여름·가을·겨울 기본 수는 12·10·8·6마리이며 동일 종 추가 생성이 가능하다. |
| [Wildlife.xlsx](../DataTable/Excel/Wildlife.xlsx) | 동물 모델 15개, 출현 그룹 2개, 기존 출현 항목 15개 | 실제 화면에 쓰는 모델, 크기·반경·서식지와 3D 배치 설정. 기본 사냥의 종 추첨은 위 두 NOAH 테이블을 사용한다. |

**관리 시 주의할 차이**가 하나 있다. 출현 엑셀의 `overview!B3`에는 종별 확률을 `Wildlife.xlsx`에서 읽는다고 적혀 있다. 현재 기본 사냥 코드가 읽는 가중치는 `NOAH_HuntingEncounter.xlsx`의 `EncounterEntry.BaseWeight`다. 총 재발사 간격, 로프 등급별 내구도·피해 계산, 와이어 길이·수명은 현재 C#에서 관리한다. [실제 종 추첨](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingWildlifeSpawner.cs#L177) · [종별 능력치와 외형 연결](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingSpeciesTable.cs#L44)

## 기존 요청과 플레이에서 체감할 차이

1. **일반 총 재발사 간격이 요청한 1초보다 짧다.** 현재 핸드 건·슬립·스턴 라이플은 31/60초(약 0.52초), 래피드 건은 6/60초(0.10초), 두 산탄 계열은 61/60초(약 1.02초) 간격이다. 11월 26일 검증은 이 무기별 간격을 NDS 기준으로 통과 처리했다. [발사 간격과 탄약 소모](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingGunKit.cs#L64)
2. **끌려오는 동물이 단계적으로 보일 수 있다.** 로프는 3D 거리로 판정한다. 동물의 수평 위치는 초당 60회 갱신한 값을 모델에 직접 적용하고, 렌더 프레임 사이의 수평 위치 보간은 없다. 오늘은 화면에서 현상을 재현하지 못했다. [당김 이동](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingRopeCapture.cs#L663) · [모델 위치 적용](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingWildlifeAgent.cs#L1876)
3. **코끼리 외형만으로 포획 난이도를 알 수 없다.** 8개 원본 종이 같은 코끼리 외형을 쓴다. 종별 단계와 저항을 로프 피해표에 대입하면 이 중 1종은 기본 로프로 HP를 깎을 수 있고, 나머지 7종은 기본 로프의 HP 피해가 0이다. 원을 그려 표식을 붙인 뒤 실제 포획은 `READY`에서 손으로 회수해야 완료된다. [종 데이터](../DataTable/Excel/NOAH_HuntingSpecies.xlsx) · [등급별 피해표](../Client/Assets/ProjectZ/MapEdit/Runtime/NdsRopeRules.cs#L98)
4. **로프의 3칸 한계는 매 순간의 동물과 손끝 사이 거리다.** 동물이 따라와 그 간격을 유지하면 전체 이동 경로는 3칸을 넘을 수 있다. 당김을 놓고 다시 잡을 때 내구도가 회복되는 동작도 로프가 강하게 느껴질 수 있는 요인이다. [3D 거리 측정](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingRopeCapture.cs#L605) · [대기 상태의 내구도 복구](../Client/Assets/ProjectZ/MapEdit/Runtime/HuntingCaptureTarget.cs#L201)

## 검증 기록과 남은 범위

- **11월 26일 Unity 실제 실행**에서 통합 검사 32/32, 씬 재로드·저장 검사 20개, 용량 선택 검사 11개를 통과했다. 60.010초 연속 플레이에서 4,912프레임, 런타임 오류 0건이 기록됐다. 가장 긴 프레임 간격은 1.84초였다. [통합 결과](Validation/Hunting_Unity_Integration_Iteration14_2026-11-26.json) · [재로드](Validation/Hunting_Iteration14_Reload.json) · [연속 플레이 원본 기록](Validation/Hunting_Iteration14_Live.json)
- **11월 28일 현재 PC**의 Unity 에디터 로그에서 `HuntingGround` 로드와 봄 사냥 출발을 확인했다. 해당 사냥은 기본 12마리와 추가 3마리로 총 15마리를 생성했다. 이번 점검에서는 실시간 에디터 화면 연결을 확보하지 못해 새 플레이 검사는 수행하지 않았다.
- **NDS 원본 미검증 2건**은 산탄 데이터 한 바이트의 용도와 시각 효과 슬롯 10개의 수명·재사용 처리, 그리고 장시간 경과·포획·이탈 후 보충 스폰의 전체 조건이다. 산탄 중앙과 주변 6개 판정, 최초 스폰과 포획 직후의 처리는 검증된 범위다. [14차 판정 기준과 미검증 항목](Validation/Hunting_Planner_Iteration_14_2026-11-26.md)
