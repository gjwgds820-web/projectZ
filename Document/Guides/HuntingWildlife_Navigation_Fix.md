# 동물 도주 중 끼임 수정

작업 경로: `D:\project\projectZ` · 2026-11-17

## 확인한 원인

이동 중에는 다른 동물의 몸 반경을 확인해 정지했지만, 경로 탐색과 경로 단축은 나무·바위·지형만 검사했습니다. 따라서 경로를 다시 구해도 같은 상대 동물 앞으로 가면서 서로 계속 멈출 수 있었습니다.

수정 전 코드를 유니티 Play Mode에서 재현한 결과, 정면으로 도주하는 두 마리가 **60초의 시뮬레이션 후에도 교착 상태**였습니다. 사용자 스크린샷의 실행 상태 자체를 보존한 재현은 아니며, 같은 이동 코드에 충돌 상황을 구성한 검증입니다.

## 적용한 동작

- 경로 탐색, 경로 단축, 실제 이동 및 로프에 끌리는 이동이 동일한 동물 간 간격 판정을 사용합니다. 몸 반경의 합에 0.12를 더한 간격을 확보합니다.
- 약 0.6초 동안 막히면 현재 동물 위치를 반영해 우회 경로를 다시 찾습니다.
- 우회할 수 없는 경우 이동 가능한 지형에서 옆으로 비키거나 물러납니다. 동물 간 우선순위를 정해 양쪽이 같은 행동을 반복하는 상황을 줄였습니다.
- 숨는 지점을 차지한 쉬는 동물에게는 비켜가기를 요청합니다. 잠들었거나 포획 가능 상태이거나 로프에 끌리는 동물에게는 비켜가기를 강제하지 않습니다.
- 잠시 비킨 뒤에도 원래 도주 목표를 유지합니다. 도주 경로가 끝났을 때 일반 배회용 휴식을 넣지 않습니다.
- 처음부터 겹쳐 있으면 간격이 벌어지는 이동은 허용합니다. 지형을 통과하거나 순간이동해 탈출시키지는 않습니다.

## 검증

`Document/Validation/HuntingWildlife_Navigation_Validation.txt`에 실행 결과를 기록했습니다.

전용 검사 15건: 정면 교행, 서로 다른 몸 크기, 잠든 동물 우회, 숨는 지점의 쉬는 동물 양보, 숲 입구 10곳에 두 마리 동시 도주, 초기 겹침 해소. 이동 중 지형 안전, 몸 간격 및 프레임 이동 거리도 검사합니다.

기존 검사: 육지 7·바다 3 스폰과 도주 지형, 숨기와 재등장, 터치 고정 시 로프 동작, 로프 통합 동작, 야간 수면.

다시 실행하려면 HuntingGround에서 Play 후 `Tools > Project Z > Wildlife > Validate Animal Avoidance (Play Mode)`를 선택합니다. 검사는 임시 동물을 사용하고 끝나면 제거합니다.

수정 파일:
- `Client/Assets/ProjectZ/Scripts/Wildlife/HuntingWildlifeAgent.cs`
- `Client/Assets/ProjectZ/Scripts/Wildlife/HuntingWildlifeArea.cs`
- `Client/Assets/ProjectZ/Editor/Validation/Wildlife/HuntingWildlifeNavigationValidation.cs`
