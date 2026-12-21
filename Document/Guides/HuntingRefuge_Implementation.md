# 몬스터 터치 포획 시도 · 도주 · 은신

적용 씬: `Client/Assets/ProjectZ/Scenes/HuntingGround.unity`
갱신: 2026-11-16

## 현재 동작

1. 평상시에는 동물들이 자유롭게 이동합니다. 숲이나 동굴에 들어갔다는 이유만으로 자동으로 숨지 않습니다.
2. Game 화면에서 몬스터 A를 클릭하거나 한 손가락으로 탭하면 A만 포획 시도 상태가 됩니다.
3. A의 머리 위에 노란색 `!`가 표시되고, 도주 목표 속도가 해당 동물 기본 이동속도의 **1.5배**가 됩니다. 출발과 도착에는 기존 가속·감속이 적용됩니다.
4. 동굴·숲·깊은 바다 중 실제 경로 길이가 가장 짧은 도달 가능한 은신처를 찾습니다. 육지/바다 종류를 우선하지 않으며 필요하면 해안을 건너거나 원래 맵 밖으로 이동합니다. 로프에 묶인 상태에서도 이 도주를 계속합니다.
5. `Entrance`를 거쳐 `HidePoint`까지 실제로 이동한 뒤 모습과 충돌 판정이 사라집니다. 이미 은신처 안쪽에 있고 안전하게 갈 수 있으면 HidePoint로 바로 이동합니다.
6. 숨은 뒤 게임 시간 **30초마다 50%** 확률로 재등장을 추첨합니다. 실패하면 숨은 상태로 다음 30초를 기다립니다.
7. 성공하면 `ExitPoint` 또는 주변 6단위 안의 안전한 빈 위치에 나타납니다. 출구 주변이 막혀 있으면 다음 30초에 다시 시도합니다.
8. 재등장하면 포획 시도 상태와 `!`가 해제되고 일반 이동으로 돌아갑니다. 다시 탭하면 새 포획 시도가 가능합니다.

같은 동물을 도주 중에 반복해서 탭해도 경로·포획 시도 횟수·은신 타이머를 초기화하지 않습니다. 다른 몬스터를 탭하면 그 몬스터도 별도로 반응합니다. 숨은 동물은 선택할 수 없습니다.

이 문서는 **포획 시도와 도주 반응**을 설명합니다. 이후 추가한 로프·HP·손 도구 회수 및 도구별 입력은 `Document/Guides/HuntingRope_Implementation.md`를 참고하십시오. 아래 탭/드래그 설명은 HAND 도구에 해당합니다. 보상 지급은 아직 구현하지 않았습니다. 30초·50%는 ProjectZ에서 지정한 규칙이며, 디지몬 챔피언십의 원본 수치를 확인한 값은 아닙니다.

## 입력과 낮·밤

- PC: 마우스 왼쪽 클릭. 모바일: 한 손가락 탭. 누른 뒤 놓을 때 탭을 판정합니다.
- 12픽셀을 넘는 드래그, 두 손가락 조작, UI 위 입력은 포획으로 처리하지 않습니다.
- Curved World로 굽어진 화면상의 몬스터 위치를 기준으로 선택하고 `!`를 표시합니다.
- 21:00~07:00에는 기존대로 잠듭니다. 자고 있는 A를 탭하면 **A만 깨어서 도주**하며 다른 동물은 계속 잡니다.
- 도주하다 숨은 상태이거나 밤에 재등장한 동물은 잠듭니다.
- 게임 일시정지 중에는 은신 30초 타이머가 진행되지 않습니다.

## 은신처 위치 수정 방법

현재 씬에 직접 편집할 수 있는 은신처 **19곳**을 배치했습니다.

| Hierarchy 오브젝트 | 수 | Scene 표시 색 |
| --- | ---: | --- |
| `Wildlife_Refuges/Cave_01` | 1 | 노란색 |
| `Wildlife_Refuges/Forest_*` | 10 | 초록색 |
| `Wildlife_Refuges/DeepSea_*` | 8 | 청록색 |

1. Play를 정지합니다.
2. Hierarchy에서 `Wildlife_Refuges`를 펼치고 수정할 은신처를 선택합니다.
3. 아래 자식 오브젝트를 선택해 Move 도구로 위치를 옮깁니다. Scene의 Gizmos를 켜면 점과 연결선이 보입니다.
4. 은신처 부모 오브젝트의 Inspector에서 **이동 경로 / 배치 검증** 버튼을 누릅니다.
5. 경고가 없으면 씬을 저장하고 다시 Play하여 확인합니다.

| 자식 오브젝트 | 역할 | 표시 |
| --- | --- | --- |
| `Entrance` | 동물이 먼저 접근할 입구 | 와이어 큐브 |
| `HidePoint` | 실제로 도착하면 모습을 감출 내부 위치 | 구 |
| `ExitPoint` | 재등장할 출구 기준 위치 | 작은 구 |

동굴은 입구와 내부 바닥을 연결했고, 천장의 높은 바위 때문에 바닥 전체가 막히지 않도록 이동 판정을 수정했습니다. 기둥과 낮은 바위는 계속 장애물입니다.

숲의 HidePoint는 나무 줄기 안이 아니라 동물이 걸어갈 수 있는 빈 공간에 놓으십시오. 동굴·숲 지점은 육지, 깊은 바다 지점은 바다 위여야 합니다. 깊은 바다의 HidePoint는 해안에서 충분히 떨어져 있어야 합니다. 입구와 HidePoint는 최소 0.8단위 떨어져 있어야 합니다. 연결되지 않거나 막힌 지점은 Inspector에서 경고하며 실제 은신처 목록에서 제외됩니다.

`Interior Radius`는 이미 내부에 있는 동물이 HidePoint로 바로 접근할 수 있는 범위입니다. 자동으로 숨게 만드는 트리거 범위나 확률이 아닙니다.

다른 씬에서 기본 은신처를 처음 만들 때는 `Tools > Project Z > Wildlife > Create Editable Refuge Points`를 사용할 수 있습니다. 이미 연결된 은신처의 편집 위치는 이 메뉴를 다시 실행해도 덮어쓰지 않습니다.

## 조절 가능한 값

Hierarchy의 `Wildlife_Random`에 있는 `HuntingWildlifeArea`에서 수정합니다.

| Inspector 항목 | 현재 값 | 의미 |
| --- | ---: | --- |
| Flee Speed Multiplier | 1.5 | 포획 시도 중 기본 이동속도 배율 |
| Hidden Check Seconds | 30 | 은신 후 재등장 추첨 간격(게임 초) |
| Hidden Return Chance | 0.5 | 매 추첨의 재등장 확률 |
| Extra Sea Width | 30 | 기존 맵 바깥 각 방향에 추가한 이동 폭 |
| Deep Sea Distance | 12 | 이동 격자로 계산한 해안과의 최소 거리 |
| Navigation Height | 1.8 | 바위 아래를 통과할 때 확인하는 높이 |
| Refuge Root | Wildlife_Refuges | 편집용 은신처 부모 Transform |

기존의 입장 시 30% 자동 은신, 첫 15초 은신 제한, 재등장 후 45초 제한은 제거했습니다. 이동속도 배율과 위 설정은 씬에 저장되며, 이번 작업에서는 동물 출현 Excel/JSON 테이블을 변경하지 않았습니다.

기존 육지 7마리 + 바다 3마리 랜덤 출현, 육지↔바다 이동, 바다 두 가지 표시 방식, 확장 바다 이동은 유지됩니다. 원래 맵 경계를 벗어난 동물을 강제로 복귀시키지 않습니다. 무한 맵은 아니므로 확장한 바다의 최외곽에는 이동 경계가 있습니다.

## 확인과 로그

Play 후 Game 화면에서 몬스터를 클릭하십시오. Console에서 아래 문자열로 확인할 수 있습니다.

| 로그 | 내용 |
| --- | --- |
| `[Wildlife][Capture]` | 포획 대상, 시도 횟수, 도주할 은신처 |
| `[Wildlife][Hide]` | 실제 은신 시작, 은신처, 추첨 간격·확률 |
| `[Wildlife][Return]` | 추첨 번호·난수·성공 기준, 재등장 또는 대기 이유 |
| `[Wildlife][Sleep]` | 수면·기상 상태와 시각 |

Play 중 몬스터의 `HuntingWildlifeAgent` Inspector에서도 상태와 남은 시간을 확인하고 **이 동물 포획 시도** 버튼으로 테스트할 수 있습니다.

![머리 위 느낌표 표시](../Media/HuntingCapture_Alert.png)

## 검수 결과

- Unity 네이티브 스크립트 컴파일 성공.
- 모든 편집용 은신처 19곳의 좌표·서식지·연결 경로 검증 통과.
- 실제 Input System 마우스·터치 이벤트 주입으로 드래그 무시, 두 손가락 무시, 단일 터치 시 A만 포획 시도 상태로 전환되는 것을 확인했습니다. 실제 모바일 기기 빌드는 이번 검수에 포함하지 않았습니다.
- UI 위 입력 무시, 반복 입력 방지, 숨은 몬스터 선택 방지, 야간 A만 기상, 1.5배 목표 속도, 느낌표 표시·제거 검증 통과.
- 동굴·숲·바다 모두 내부까지 걸어서 은신, 30초 이전 추첨 없음, 30/60초 실패 후 90초 재등장, 50% 경곗값, 야간 재등장 수면, 출구 혼잡, 표시·충돌 복원 검증 통과.
- 원래 맵 경계를 넘는 왕복 이동 및 10개 시드의 육지 7 + 바다 3 초기 배치 검증 통과.
- 물 두 방식에 대해 29,282개 표면 샘플과 20개 시드 배치 계획 검증 통과.
- 화면 캡처에서 몬스터 머리 위 `!`를 확인했습니다.
- 씬과 코드는 저장했고, 커밋하지 않았습니다.

재검수 메뉴:

- `Tools > Project Z > Wildlife > Validate Exterior Sea and Refuges`
- `Tools > Project Z > Wildlife > Validate Hiding and Return (Play Mode)`
- `Tools > Project Z > Wildlife > Validate Touch Capture (Play Mode)`

## 주요 코드

- `Scripts/Hunting/Capture/HuntingCaptureInput.cs`: 클릭·터치·드래그 구분, UI 제외, Curved World 화면 선택.
- `Scripts/Hunting/Capture/HuntingCaptureIndicator.cs`: 도주 중 머리 위 `!` 표시.
- `Scripts/Wildlife/HuntingWildlifeAgent.cs`: 개별 포획 시도 상태, 1.5배 도주, 은신·재등장·수면.
- `Scripts/Wildlife/HuntingWildlifeArea.cs`: 이동 가능 영역, 장애물 높이, 은신처 연결과 경로 선택.
- `Scripts/Wildlife/WildlifeRefugeZone.cs`: 입구·내부·출구 편집 및 검증, Gizmos.
- `Scripts/Hunting/HuntingCameraController.cs`: 몬스터 탭과 카메라 드래그 간 입력 조정.
- `Editor/Wildlife/WildlifeCaptureSetup.cs`: 씬용 은신처·입력·표시 컴포넌트 구성.
- `Editor/Wildlife/WildlifeRefugeZoneEditor.cs`: 편집 버튼, 상태 표시, Scene 이동 핸들.
- `Editor/Validation/Wildlife/WildlifeCaptureValidation.cs`, `Editor/Validation/Wildlife/WildlifeRefugeValidation.cs`: 동작 검증.

위 경로의 기준 디렉터리는 `Client/Assets/ProjectZ`입니다.
