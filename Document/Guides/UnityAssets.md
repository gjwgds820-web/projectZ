# Project Z의 Unity 폴더

Unity에서 [Client](../../Client/)를 열고 Project 창의 [Assets](../../Client/Assets/)를 펼친다. 게임은 **ProjectZ**, 입력과 그래픽 설정은 **Settings**, 외부 패키지는 **ThirdParty**에서 찾는다.

## 시작할 씬

| 작업 | 씬 |
| --- | --- |
| 동물원 운영과 배치 | [ZooMain](../../Client/Assets/ProjectZ/Scenes/ZooMain.unity) |
| 사냥과 포획 | [HuntingGround](../../Client/Assets/ProjectZ/Scenes/HuntingGround.unity) |
| 상점 화면 편집 | [ZooShop](../../Client/Assets/ProjectZ/Scenes/ZooShop.unity) |

상점 구매와 복귀는 ZooMain에서 상점을 열어 확인한다. 기존 SampleScene은 [Scenes/Samples](../../Client/Assets/ProjectZ/Scenes/Samples/)에 있다. [Android 테스트 APK](AndroidTestBuild.md)에는 위 표의 세 씬만 순서대로 포함한다.

## ProjectZ 안에서 찾기

| 폴더 | 내용 |
| --- | --- |
| [Scripts/Zoo](../../Client/Assets/ProjectZ/Scripts/Zoo/) | 사육장은 Exhibits, 입장료·직원·저장은 Management, 건물과 길은 Placement, 방문객과 항구는 Visitors, 동물원 화면은 UI |
| [Scripts/Hunting](../../Client/Assets/ProjectZ/Scripts/Hunting/) | 사냥 세션과 필드, 포획 조작은 Capture, 장비와 소지품은 Equipment, 시간과 행동 규칙은 Simulation |
| [Scripts/Shop](../../Client/Assets/ProjectZ/Scripts/Shop/) | 상점 화면과 상품 상세, 포획 한도 |
| [Scripts/Wildlife](../../Client/Assets/ProjectZ/Scripts/Wildlife/) | 동물 생성과 이동, 은신처, 동물 데이터 읽기 |
| [Scripts/Shared](../../Client/Assets/ProjectZ/Scripts/Shared/) | 씬 이동, 공통 UI 그리기, 곡면 표현 제어 |
| [Editor](../../Client/Assets/ProjectZ/Editor/) | 계정 초기화와 제작 도구. 게임 기능 검사는 Validation 아래의 Zoo, Hunting, Wildlife에 있다. |
| [Maps](../../Client/Assets/ProjectZ/Maps/) | 동물원·사냥터 맵 프리팹과 Zoo의 지형 메시, 재질, 텍스처, 시설 프리팹 |
| [MapAuthoring](../../Client/Assets/ProjectZ/MapAuthoring/) | 맵 제작 도구, 공통 타일 구조, 샘플, 템플릿을 함께 내보내는 단위 |
| [Art](../../Client/Assets/ProjectZ/Art/) | 포획 아이콘, 애니메이션, 재질, 물과 곡면 셰이더 |
| [Data](../../Client/Assets/ProjectZ/Data/) | WildlifeCatalog와 동물 데이터 테이블 |
| [Resources](../../Client/Assets/ProjectZ/Resources/) | 실행 중 이름으로 불러오는 테이블, 상품 그림, 장식, 발소리, 초상화 |

## 에셋을 추가하거나 이동할 때

- 기존 에셋은 Unity Project 창에서 이동한다. 외부에서 이동할 경우 같은 이름의 `.meta` 파일도 함께 옮겨 씬과 프리팹의 참조를 유지한다.
- 외부 에셋은 [ThirdParty](../../Client/Assets/ThirdParty/) 아래에 원본 패키지 단위로 둔다. Unity 패키지 관리자로 설치한 항목은 [Packages](../../Client/Packages/)에서 관리한다.
- 씬 경로는 빌드 설정과 씬 이동 코드에서 사용한다. `Resources.Load`는 Resources 아래의 상대 경로를 사용한다. 위치를 바꿀 때는 관련 로딩 코드와 [검증 도구](../Tools/)도 함께 확인한다.
