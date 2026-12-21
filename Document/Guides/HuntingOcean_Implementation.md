# HuntingGround 물 버전 2종

작업일: 2026-11-16. 적용 씬: Assets/ProjectZ/Scenes/HuntingGround.unity.

## 버전 선택

Hierarchy에서 HuntingOcean 선택 → Inspector 상단 버튼을 누릅니다.

| 버튼 | 표현 |
| --- | --- |
| 1. 육각 수면 | 기존 ZooMap의 육각 크기·방향·위치에 맞춘 경계와 얇은 안쪽 하이라이트. 물색과 잔물결은 연결됩니다. |
| 2. 현재 상태 유지 | 육각 경계를 표시하지 않는 기존 연속 수면. 저장된 기본값입니다. |

상단 메뉴 Tools → Project Z → Rendering → Water에서도 선택할 수 있습니다.
편집 모드에서 변경 후 씬을 저장하면 다음 실행에도 유지됩니다. 플레이 중 변경은 종료하면 원래 값으로 돌아갑니다.
Hex Edge Width는 경계 두께, Hex Edge Strength는 경계 진하기입니다.
맵이나 원본 물 재질을 변경한 뒤에는 Inspector의 '수면 다시 만들기' 버튼을 누릅니다.

## 공통 표현과 구성

- 단일 기본 물색, 움직이는 잔물결, 은은한 반사, 해안 포말을 공유합니다. 깊이에 따라 여러 색 띠를 만들지 않습니다.
- 육각 버전은 수면 셰이더로 타일 경계를 표현합니다. 물리적으로 분리된 육각 기둥이나 유체 시뮬레이션은 아닙니다.
- Curved World 변형을 물과 경계에도 적용합니다. 경계는 카메라 화면 좌표가 아니라 맵 좌표에 고정됩니다.
- 2,185개 원본 물 타일과 142개 원본 해안 렌더러를 시각적으로 대체합니다. 원본 메시·충돌체·이동 판정은 보존합니다.
- 해안은 설치된 KayKit의 A~E waterless 메시를 사용하고, 수면은 64개 분할 메시와 공유 런타임 재질 1개로 구성합니다.
- 두 버전 전환은 재질 파라미터만 변경합니다. 수면이나 동물을 다시 생성하지 않습니다.
- Main Camera의 Depth Texture를 켜 해안 교차 깊이를 읽습니다. 별도 반사 카메라나 Opaque Texture 복사는 추가하지 않았습니다.
- 씬 로딩이 끝난 뒤 수면/Curved World를 초기화하도록 보완해 플레이 종료 시 'The scene is not loaded' 오류를 해결했습니다.

공통 색상과 물 표현: Assets/ProjectZ/Art/Water/Materials/HuntingOcean.mat.
생성된 수면 메시·런타임 재질·해안 시각 오브젝트는 씬에 저장되지 않고 컴포넌트가 해제되면 정리됩니다.

## Unity 검증 결과

Unity 6000.3.11f1 / URP 17.3 / ProjectZ Editor에서 MCP로 검증했습니다.

- C# 컴파일 성공, 물 셰이더 오류 없음.
- 두 버전 각각 14,641개 이동 지점 비교: 총 29,282개 일치. 수면을 끈 기준 상태와 이동 가능 여부, 위치, 육지/바다 판정이 같습니다.
- 두 버전 각각 10개 시드의 스폰 계획 비교: 총 20개 계획 일치. 매 계획 육지 7마리 + 바다 3마리입니다.
- 플레이 모드에서 실제 동물 10마리와 수면 64개 청크 생성 확인.
- 20회 연속 버전 전환에서 수면 렌더러 ID와 개수 유지 확인.
- 두 버전의 낮/밤 카메라 렌더 확인. 아래 PNG는 실제 Unity 캡처입니다.
- 수정 후 플레이 진입·종료 재검증: 신규 오류 0, 최종 Console 오류 0 / 경고 0.
- 저장 후 기본값 Continuous, 편집 모드, 씬 변경사항 없음 상태를 확인했습니다.
- 모바일 기기 성능 측정은 수행하지 않았습니다.

재검증 메뉴: Tools → Project Z → Rendering → Water → Validate Both Versions.

## 실제 비교 이미지

- HuntingOcean_Hexagonal.png: 육각 / 낮
- HuntingOcean_Continuous.png: 연속 수면 / 낮
- HuntingOcean_Hexagonal_Night.png: 육각 / 밤
- HuntingOcean_Continuous_Night.png: 연속 수면 / 밤

기존 Hog/Penguin 재질 변경사항은 유지했습니다. 테스트 중 Unity가 다른 동물 재질에 자동 저장한 키워드 정리는 원복했습니다. 커밋은 하지 않았습니다.