# Project Z 지도 확장

첫 사육장을 설치한 뒤 [항구 옆 지도 확장](RegionsHome.png)을 누르면 열린 구역과 앞으로 살 수 있는 땅이 보인다. 노란 표시는 구매 조건을 충족한 구역, 자물쇠는 레벨이나 선행 구역이 필요한 땅, 초록색은 이미 해금한 땅이다. 구역을 선택하면 경계와 비용이 표시된다. 골드가 부족하면 해금 버튼에 부족한 금액이 나온다.

![해금 전 확장 지도](RegionMap.png)

| 확인 항목 | Unity 플레이 화면 |
| --- | --- |
| 해금 전 화면 비율 | [4:3](RegionTablet.png) · [16:9](RegionMap.png) · [20:9](RegionWideLocked.png) |
| 서쪽 숲과 동쪽 숲 | [서쪽 선택](WestBefore.png) · [서쪽 해금](WestAfter.png) · [진행 상황](MapProgress.png) · [동쪽 선택](EastBefore.png) |
| 언덕과 고원 | [서쪽 언덕](NewArea4.png) · [북서 고원](NewArea6.png) |
| 북쪽 산맥 | [선행 조건](RegionLocked.png) · [구매 가능](MountainReady.png) · [선택](MountainBefore.png) · [해금 후](MountainAfter.png) |
| 모든 구역 해금 | [지도](MapFinished.png) · [북쪽 길 연결](ExpandedRoad.png) · [가로 20:9](RegionWide.png) |

## 다시 확인하는 방법

1. Unity에서 재생을 멈추고 **Tools → Project Z → 동물원 → 완성형 동물원 미리보기**를 실행한다. 임시 계정으로 시작하며 일반 계정의 진행 상황은 유지된다.
2. **지도 확장**에서 북쪽 산맥을 누른다. 안내를 따라 북서쪽 숲과 북서 고원, 북동쪽 숲과 북동 고원을 차례로 연다. 이 두 경로는 어느 쪽부터 진행해도 된다.
3. 산맥을 해금하면 높았던 지형이 내려가고 육각 타일 위에 길을 놓을 수 있다. 열린 구역을 다시 선택하면 **배치 편집**으로 들어간다. 구역 구매 시 그전까지의 편집은 확정된다.
4. 재생을 멈추고 **Tools → Project Z → Map → Validate Zoo Life**를 실행한다. 콘솔에서 `ZL_EXPANSIONS PASS`와 `Zoo life PASS`를 확인한다.

## 검증 범위

Unity 6000.3.11f1의 Windows 에디터에서 분리한 프로젝트와 임시 저장 파일로 검사했다. 에디터 검사와 플레이 모드 화면 확인은 별도로 수행했다. 이 기록은 Android 기기 테스트를 포함하지 않는다.

- 일반 화면에서 서쪽 숲, 동쪽 숲, 북쪽 산맥의 화면 좌표를 선택해 해당 구역 상세 창이 열리는지 확인했다. 1200×900, 1600×900, 2000×900에서 지도 표시 9개가 보였다.
- 운영 중인 동물원이라 구매 도중에도 입장 수입이 들어온다. 산맥 화면은 2,238골드에서 600골드가 빠지고 입장료 154골드가 들어와 1,792골드가 됐다. 별도 검사에서는 수입을 고정해 구역별 차감액을 대조했다.
- 664개 지표 타일 중 잠긴 373개가 9개 구역에 정확히 한 번씩 포함됐다. 모든 구역을 해금한 후에도 지표 타일과 육각 테두리가 유지됐다.
- 레벨 미달, 골드 부족, 선행 구역 누락, 중복 결제를 차단했다. 저장 실패 시 골드와 지형을 보존했고 손상된 기록은 백업에서 복구했다.
- 확장 전후 길 편집과 되돌리기, 재접속 후 잔액·지형·도로 복원, 북쪽 사육장 설치 및 정문에서 사육장까지의 방문 경로를 검사했다.

[기획과 가격표](../../Design/ZooOpening.md#지도-확장) · [테이블](../../../Client/Assets/ProjectZ/Resources/Tables/ZooExpansion.json) · [검사 코드](../../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooExpansionChecks.cs) · [실행 결과](checks.txt)
