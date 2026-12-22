# Project Z 구현 현황과 개선 제안

2026년 12월 22일 · `main` · `e27c064d` · Unity 6000.3.11f1

프로젝트의 C# 코드, 실제 게임에서 읽는 JSON 테이블, 씬과 검사 코드를 기준으로 정리했다. 경제 수치는 동작을 설명할 때만 사용했다. 상품 가격, 과금 효율, 성장 속도의 적정성은 이번 검토에서 제외했다.

## 핵심 판단

**첫 개장까지의 흐름과 이후 수집·운영·확장 과정이 연결돼 있다.** 사냥이나 분양 도중 앱이 중단됐을 때의 처리, 오프라인 정산 순서, 배치와 채용 화면에서 결과를 예측하기 어려운 부분부터 개선하는 것을 권한다.

### 권장 작업 순서

1. **저장·복구** — 잘못된 지도 편집 한 건 때문에 정상 백업까지 사용할 수 없게 되는 문제를 먼저 고친다. 일반 사냥 중 회수한 동물의 임시 저장도 추가한다.
2. **오프라인 정산** — 재실행과 복귀 시 적용하는 관리 레벨, 저장 재시도 시 정산 대상 시간을 통일한다.
3. **사냥 출발과 분양** — 포획 가능한 장비를 확인한 뒤에만 보호소 분양을 진행한다. 개별·일괄 분양의 보호 조건을 통일한다.
4. **진행 안내** — 미구현 외부 구매 대사, 첫 영업 레벨, 사냥 시간 규칙을 정리한 뒤 도감과 배치·채용 화면을 다듬는다.

[이번 검증 결과](#이번-검증-결과)에서 실제로 재현한 문제와 측정값을 볼 수 있다. 일반 사냥 강제 종료 시의 포획 손실과 보호소 일괄 분양의 경고 차이는 코드 검토 결과이며, 별도 계정으로 강제 종료·분양을 직접 실행하지 않았다.

### 처음 시작한 유저

| 순서 | 현재 진행 | 확인할 점 |
| --- | --- | --- |
| 1 | 중앙 환영 대화 → 30G로 초원 구매 → 드래그 배치 → 정문까지 길 자동 연결 | 배치를 취소해도 구매 내역은 유지된다. |
| 2 | 동물 획득 방법 소개 → 초원섬 → 기본 삼베 로프 직접 장착 | 외부 동물 구매는 대사에만 등장한다. 첫 사냥에는 수송소가 필요 없다. |
| 3 | 로프 사용 → 동굴 도주 → 설명 확인 → 3초 뒤 체력 1로 재등장 → 손으로 회수 → 두 번째 포획 | 토끼·가젤·얼룩말 중 한 종 두 마리가 등장한다. 조기 귀환과 제한 시간 진행을 막는다. 완료 전 앱을 종료하면 첫 사냥을 다시 시작한다. |
| 4 | 동물원 귀환 → 240G 일회 지급 → 두 마리 배치 → 한 마리 쓰다듬기·먹이 주기 | 두 번째 개체는 독립적으로 돌볼 수 있다. 현재 사육장은 한 종만 허용한다. |
| 5 | 개장 버튼 → 폭죽 → 첫 손님 카메라 추적 → 관람·먹이 체험 | 첫 체험 먹이는 매출에서 제외된다. 연출은 건너뛸 수 있다. |
| 6 | 상점에서 수송소 구매·설치 → 다음 사냥 → 귀환 동물을 배치·입소·분양 → 새 사육장과 지역 확장 | 미처리 귀환 동물이 있으면 다음 사냥을 제한한다. 보호소의 잠금 해제 동물은 다음 출발을 확정할 때 일괄 분양된다. |

[환영 화면](ZooTutorial_Welcome.png) · [상점](ZooTutorial_Shop.png) · [동굴 도주](ZooTutorial_Cave.png) · [첫 돌봄](ZooTutorial_Care.png) · [개장 연출](ZooOpening_Tour1.png) · [진행 규칙](../Design/ZooOpening.md)

## 구현 범위

| 분야 | 실제 적용된 동작 | 근거 |
| --- | --- | --- |
| 월드와 길 | 육각형 지도, 이동·확대, 끌어서 배치, 길 연결·철거, 장애물과 접근성 검사, 편집 취소·복원. 공원 내 관람 동선은 길을 따른다. | [배치](../../Client/Assets/ProjectZ/Scripts/Zoo/Placement/ZooPlacement.cs) · [방문객](../../Client/Assets/ProjectZ/Scripts/Zoo/Visitors/ZooVisitors.cs) |
| 확장과 사육장 | 레벨·골드·선행 구역 조건으로 좌우 숲과 후방 산맥 등 9구역을 연다. 환경별 구매 한도는 초기 3개에서 확장에 따라 초원 22, 숲 15, 수변 8까지 증가한다. 숲·수변 상품은 대응 사냥터 구매가 선행된다. 기본 외관과 두 번의 개조, 공사 시간, 동시 공사 1곳 제한이 있다. | [확장표](../../Client/Assets/ProjectZ/Resources/Tables/ZooExpansion.json) · [45곳 배치 검사](../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooDistrictChecks.cs) |
| 배치 효과 | 길과 조경의 조합에 따라 추가 관람, 광장, 양방향 접근, 수련, 테마 정원 효과가 생긴다. 아이템을 옮기거나 회수하면 현재 배치로 다시 판정한다. | [구역 판정](../../Client/Assets/ProjectZ/Scripts/Zoo/Placement/ZooPlacement.Districts.cs) |
| 상점·보관함 | 별도 상점 씬의 대분류와 중분류, 가로 스크롤 2줄 진열, 상세·구매 확인, 수량 선택, 골드 차감 연출, 외부 보관함과 배치. 장식·조경 22종은 상품별 5개까지, 구매한 개체별 첫 배치에 2XP씩 주고 회수해도 유지한다. | [상품 목록](../../Client/Assets/ProjectZ/Scripts/Shop/ZooMapView.Shop.cs) · [상점 화면](../../Client/Assets/ProjectZ/Scripts/Shop/ZooMapView.Storefront.cs) |
| 사냥터·동물 | 초원섬 22종, 단풍숲 15종, 노을 호수 8종으로 도감과 모델은 총 45종이다. 142는 내부 행동·능력치 프로필 수다. 일반 출현표는 지역·계절·낮밤에 따라 달라진다. | [출현 규칙](../Design/HuntingShopArt.md) · [모델 대응표](../../Client/Assets/ProjectZ/Resources/Tables/HuntingSpeciesModels.json) |
| 장비·포획 | 영구 로프 12종, 탄약 12종, 유인 8종, 함정 8종, 와이어 6종. 기본 로프 외에는 레벨 해금 후 구매한다. 탄약 1개는 1발이며 소모품은 사용 시 줄어든다. 로프 그리기, 도주·은신, 상태 변화, 손 회수와 귀환 처리. 한도는 2마리에서 최대 5마리까지 올릴 수 있다. | [장비](../../Client/Assets/ProjectZ/Scripts/Hunting/Equipment/HuntingShop.cs) · [포획 한도](../../Client/Assets/ProjectZ/Scripts/Shop/ZooCaptureLimit.cs) |
| 등급·교감 | 회수한 개체마다 일반·고급·희귀·에픽·레전더리를 80·10·5·4·1%로 판정한다. 도감은 최고 등급·첫 포획·분양 이력을 유지한다. 개체별 먹이·쓰다듬기, 간식, 공놀이, 이름 짓기, 사진과 친밀도 반응이 있다. | [등급과 교감](../Design/ZooBond.md) · [개체 기록](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooShelter.cs) |
| 성장·매출 | 배치 동물 등급·친밀도, 직원 등급, 시설 업그레이드, 장식 경험치가 관리 점수에 반영된다. 최고 레벨은 유지한다. 기본 입장료 100G에 레벨당 1G를 더한다. 관람 중 각 사육장에서 먹이 구매 기회를 한 번씩 판정하고, 1인당 구매 가능 장소 수를 레벨에 따라 늘린다. | [관리 점수와 먹이](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooManagement.cs) |
| 세트·손님 | 같은 사육장의 동종 마릿수와 동물원 전체의 서로 다른 종수를 별도로 센다. 3단계는 관람 시 표값의 5% 추가, 5단계는 먹이 구매 확률 10%p 증가다. 여객선, VIP, 매점·주스·기념품·쉼터 및 항구 업그레이드가 있다. | [세트표](../../Client/Assets/ProjectZ/Resources/Tables/ZooSets.json) · [방문객표](../../Client/Assets/ProjectZ/Resources/Tables/ZooVisitors.json) |
| 직원·휴식 | 후보 테이블 54명 중 3명을 제시한다. 이름·성별·전문 환경·고정 등급, 고용·닫기·교체·새로고침이 있다. 하루 무료 1회 후 골드 1회, 다이아 2회이며 별도 새로고침은 50다이아다. 신입은 급식, 숙련은 쓰다듬기 추가, 수석은 휴식 중 대체 근무 지원. 공용 사무실에 가구 4세트를 배치해 휴식·돌봄 시간을 줄인다. | [고용](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooKeepers.cs) · [공동 사무실](../Design/ZooStaff.md) |
| 영업과 부재 | 현실 5초가 게임 1분이며 영업은 09~20시다. 사냥 중 동물원 운영과 오프라인 정산을 각각 처리한다. 미급식·직원 스트레스는 자동 돌봄 지연과 인기도 하락으로 이어진다. 장기 부재 매출은 최대 게임 12일치 표본을 반복하여 추정한다. | [정산 설계](../Design/ZooOffline.md) · [정산 코드](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooOffline.cs) |
| 운영·빌드 | 계정 초기화, 빌드명·버전·코드 설정, Unity Android 테스트 APK와 빌드 폴더 열기가 있다. 가로 화면과 개발용 다이아 충전을 지원한다. 0.1.3의 셰이더 경고 0건은 당시 빌드 기록이다. | [빌드 안내](../Guides/AndroidTestBuild.md) · [셰이더 검증](AndroidShaders_2026-12-21/README.md) |

## 기획과 사용성 개선

| 우선순위 | 현재 나타나는 상황 | 권장 변경 |
| --- | --- | --- |
| 높음 | 튜토리얼이 두 가지 획득 방법을 소개하지만 외부 구매 화면은 없다. | 구매 기능을 열기 전에는 “외부 입양은 추후 열립니다”로 안내한다. |
| 높음 | 보호소에 임시로 맡긴 개체가 다음 출발 때 분양된다. 개별 분양의 경고와 일괄 분양의 경고가 다르다. | 입소 시 처리 시점을 알리고, 출발 확인창에서 바로 보호·제외하게 한다. 첫 포획과 에픽 이상을 명시하고 변경된 대상과 합계를 재확인한다. |
| 높음 | 개장 전에 일반 두 마리만 배치해도 관리 점수 20점, 최소 Lv.2다. 첫 유료 입장은 101G 이상이고 먹이 구매가 이미 가능하다. | 기존 성장 규칙을 유지한다면 개장 안내에서 달성 레벨과 추가 수익을 보여 준다. Lv.1 영업이 필수라면 최초 레벨 반영 시점만 별도로 정한다. |
| 높음 | 과거 요청은 일반 사냥 3분, 첫 사냥 12~15시, 이후 무작위 시간대였다. 현재 일반 사냥은 게임 3시간인 실제 15분이며 출발은 동물원 시계와 연동된다. 첫 사냥 중에는 시간이 멈춘다. | 시간 기준을 기획에서 확정한다. 준비 화면에 현재 출발 시각과 예상 종료 시각을 함께 표시하고 관련 검사를 같은 기준으로 유지한다. |
| 중간 | 도감은 발견한 종의 기록만 보여 준다. 일반 사냥에서 16종은 한 계절에만 나오므로 여러 번 찾아도 만나기 어렵다. | 미발견 실루엣과 사냥터·계절·밤낮 힌트를 표시한다. 예를 들어 비둘기는 봄 낮, 육지거북은 여름 낮에만 출현한다. |
| 중간 | 사육장 명단에 이미 거주 중인 동물까지 “배치 가능” 숫자로 잡힌다. 정원이 가득 차도 배치 버튼을 누른 뒤 거절될 수 있다. | 거주 중, 새로 배치 가능, 다른 사육장에서 이동, 빈자리 없음으로 구분한다. |
| 중간 | 동물원 레벨은 하선하는 일행 사이의 간격을 2.8초에서 1.8초까지 줄인다. 배 운항과 승객 수는 항구 단계의 영향을 받는다. | 항구 업그레이드 화면에 배 운항 간격과 예상 승객 수를 표시한다. 레벨 상승 시 어떤 간격이 단축되는지 구분한다. |

## 코드 수정 우선순위

P1은 저장·보유 자산·사냥 진행에 영향을 주는 문제다. P2는 화면과 실제 결과의 차이, P3는 계정이 성장했을 때 측정해야 할 성능 위험이다. 아래 제안은 코드에 적용하지 않았다.

### P1. 포획·분양·복구

| 항목 | 재현 조건과 현재 처리 | 수정 방향과 통과 기준 |
| --- | --- | --- |
| 일반 사냥 도중 포획 유실 | 한도가 2마리 이상일 때 한 마리를 손으로 회수하고 귀환 전 프로세스가 종료된다. [체크포인트](../../Client/Assets/ProjectZ/Scripts/Hunting/HuntingSession.cs#L207)는 공원 시계를 저장하고 [포획 기록](../../Client/Assets/ProjectZ/Scripts/Hunting/HuntingSession.cs#L248)은 종료가 확정돼야 쓴다. 소비한 [탄약·물품](../../Client/Assets/ProjectZ/Scripts/Hunting/Equipment/HuntingInventory.cs#L144)과 출발 시 분양 내역은 남는다. | 일반 사냥은 회수 직후 사냥 ID·개체 순번·등급을 임시 기록한다. 강제 종료와 정상 귀환 재시도 모두에서 한 개체가 한 번만 인계돼야 한다. 첫 사냥 재도전 정책은 분리한다. |
| 장비 없는 출발 | [장비 토글](../../Client/Assets/ProjectZ/Scripts/Hunting/Capture/HuntingRopeCapture.cs#L304)로 마지막 장비를 해제할 수 있다. [출발 조건](../../Client/Assets/ProjectZ/Scripts/Hunting/HuntingSession.cs#L44)은 첫 사냥에만 로프를 요구한다. [일괄 분양](../../Client/Assets/ProjectZ/Scripts/Hunting/HuntingSession.cs#L163)까지 확정되면 장비가 잠긴다. | 출발 버튼과 출발 처리 함수가 같은 포획 가능 여부를 검사한다. 빈 장비·유인만 장착·탄약 없음 조건에서는 분양 전에 기본 로프 장착을 제안한다. 정상 장비를 선택하면 출발할 수 있어야 한다. |
| 보호소 일괄 분양 경고 | [개별 분양](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooShelter.cs#L97)은 첫 포획·에픽 이상·기본 지급 개체를 재확인한다. [출발 확인창](../../Client/Assets/ProjectZ/Scripts/Hunting/Capture/HuntingCaptureHUD.Session.cs#L145)에는 명단과 경고가 있으나 에픽 이상만 색으로 강조하며, [일괄 분양](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooShelter.cs#L300)은 잠금 해제 개체에 추가 검사를 적용하지 않는다. | 개별·일괄 분양이 같은 보호 규칙을 쓰게 한다. 보호 대상이 있으면 이유와 잠금 조작을 추가한다. 취소·출발 실패·명단 변경 시 개체와 골드는 그대로여야 한다. |
| 정상 백업이 있어도 지도 복구 실패 | [백업 재시도](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooState.cs#L424)는 파일 읽기까지만 감싼다. JSON을 읽은 뒤 [지도 편집 재생](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Life.cs#L38)에 실패하면 편집과 저장을 막는다. [기존 검사](../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooOpeningChecks.cs#L262)는 범위 밖 길 삭제를 거부하는 것까지만 확인한다. | 원본을 보존한 채 새 지도에서 주 파일과 백업을 각각 검증한다. 지도와 동물 위치까지 통과한 파일로만 이관하고 정상 백업의 복구 사실을 알린다. 두 파일 모두 실패한 경우에만 읽기 전용으로 유지한다. |

### P1. 오프라인 정산 경계

- **공사 완료 시점**. 재실행하면 [저장 읽기](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooState.cs#L408)에서 공사를 먼저 완료한다. 앱 복귀는 [오프라인 계산](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Offline.cs#L73) 뒤에 [공사를 완료](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Life.cs#L324)한다. 공사로 관리 레벨이 올라가는 경우 같은 부재 구간에 서로 다른 가격·먹이 구매 한도가 적용될 수 있다. 현 설계의 이탈 시점 레벨을 기록해 두 경로가 같은 기준으로 계산하도록 한다.
- **정산 저장 실패**. [상점 또는 사냥 정산창](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Offline.cs#L78)이 열려 있으면 실패 대기 중에도 [실시간 영업](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.cs#L383)이 진행될 수 있다. [재시도](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooOffline.cs#L62)가 최초 이탈부터 다시 계산한다. 최초 복귀 시각을 고정하고 실패가 해결될 때까지 영업·거래 처리를 제어한다. 일시정지와 포커스 이벤트 순서가 달라도 총 경과 시간이 같아야 한다.
- **인기도 기준 시각**. [오프라인 방문 경로](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooOffline.cs#L130)는 자동 급식·스트레스를 일괄 반영하기 전에 한 번 결정된다. 다중 사육장에서 배고픔과 교대가 바뀌는 시점을 포함해 재실행과 복귀 결과를 비교한다. 매출 추정의 정밀도와 무관하게 입력 시각을 하나로 통일한다.

### P2. 실제 결과와 화면이 다른 곳

1. **배치 가능 동물**. [환경·종 필터](../../Client/Assets/ProjectZ/Scripts/Shop/ZooMapView.PlotShop.cs#L10)를 [현재 사육장 명단](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Directory.cs#L47)에도 사용한다. 상점에서는 환경 적합 여부, 설치된 사육장에서는 정원과 개체의 현재 위치를 반영한 결과를 각각 보여 준다.
2. **채용 교체 점수**. [후보 화면](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Recruitment.cs#L193)은 후보자의 절대 점수를 표기한다. [직원 점수](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooKeepers.cs#L17) 기준 수석 15점에서 신입 5점으로 교체하면 실제 변화는 −10점이다. 최고 레벨은 유지된다는 안내와 함께 순변화를 표시한다.
3. **채용 확률**. [화면의 기본 확률](../../Client/Assets/ProjectZ/Scripts/Zoo/UI/ZooMapView.Recruitment.cs#L149)과 [잔여 후보 추첨](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooKeeperTable.cs#L94)이 다를 수 있다. Lv.9 이상에서 신입 후보가 소진되고 나머지 두 등급이 있으면 수석의 실제 다음 추첨 확률은 3/45로 약 6.67%다. 기본 표시값은 3%다. 기본 확률임을 명시하거나 남은 후보를 반영한다.

### P3. 모바일 성능 점검

- [매표·매출](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooCommerce.cs#L203)과 [소모품 사용](../../Client/Assets/ProjectZ/Scripts/Hunting/Equipment/HuntingInventory.cs#L144)에 [전체 JSON 직렬화와 동기 파일 기록](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooState.cs#L457)이 붙는다. 사육장 45개와 누적 분양 이력이 있는 계정에서 입장 집중·탄약 연속 사용 시 프레임 시간과 파일 쓰기를 먼저 측정한다. 지연이 크면 거래 순번을 기록해 소비·수익 유실을 막고 전체 저장 횟수를 줄인다.
- [편집 이력 복원](../../Client/Assets/ProjectZ/Scripts/Zoo/Placement/ZooPlacement.cs#L322)에서 길만 바뀔 때도 건물 점유 상태를 반복 재구성하는 구간이 있다. 길이 긴 저장의 불러오기 시간과 메모리 할당을 측정하고 건물·시설이 바뀐 경우에만 다시 계산하도록 검토한다.
- [귀환 이력 저장](../../Client/Assets/ProjectZ/Scripts/Hunting/HuntingSession.cs#L390)과 [동물원으로 인계](../../Client/Assets/ProjectZ/Scripts/Zoo/Management/ZooState.cs#L502)는 이력이 누적될수록 읽고 대조할 양이 늘어난다. 단기·장기 계정에서 귀환 시간을 비교한 뒤 인계가 끝난 이력의 요약 보관을 검토한다.

위 성능 항목은 코드에서 확인한 비용 발생 지점이다. Android 기기에서 프레임 저하를 측정한 결과는 아직 없다.

## 이번 검증 결과

검사 날짜는 2026년 12월 22일이다. 별도 Unity 프로젝트 복사본과 임시 계정에서 실행했다. `Assets/ProjectZ` 아래 C# 237개가 원본과 일치한다. 별도 재현용 코드는 복사본의 `Assets/Editor`에만 두었다. 사냥 출현표·사냥 프로필·동물 기본 정보·사육사 명단은 `DataTable/Json`과 Unity가 읽는 JSON이 각각 파일 단위로 일치했다.

### 추가 재현 실험

**잘못된 지도 기록이 있는 주 파일에서 정상 백업으로 전환되지 않았다.** 정상 계정의 사육장·토끼 배치까지 저장한 뒤 동일한 백업을 만들었다. 주 파일에만 지도 밖 좌표 `(800, 800)`의 길을 삭제하는 편집 기록 한 건을 추가했다. 주 파일의 JSON 읽기는 성공했지만 지도 복원에서 예외가 발생했다. 별도 지도에서 백업을 직접 열면 복원이 성공했다. 이 실험은 정상적인 터치가 잘못된 편집 기록을 만든다는 뜻이 아니다. 손상된 기록을 읽을 때의 복구 범위를 검증한 것이다.

**같은 부재 구간인데 앱을 다시 켜면 지급액이 달라졌다.** 한 사육장에 일반 토끼 한 마리를 둔 기존 계정 형식의 임시 데이터로 비교했다. 관리 점수 10점에서 1단계 공사를 시작하고 3,300초를 비웠다. 두 경우 모두 공사가 끝나면 20점으로 레벨이 1에서 2로 오른다. 이 실험은 레벨 경계를 만들기 위한 것이며, 신규 튜토리얼에서 한 마리만 배치했다는 뜻은 아니다.

| 복귀 방식 | 계산한 시간 | 방문객 | 입장료 | 먹이 | 합계 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 메모리 유지 후 정산 → 공사 완료 | 3,300초 | 52명 | 5,400G | 0G | 5,400G |
| 저장 재로드 → 공사 완료 → 정산 | 3,300초 | 52명 | 5,454G | 22G | 5,476G |

방문객 수는 같고 수입은 76G 차이 났다. 기존 [오프라인 정책](../Design/ZooOffline.md)의 이탈 시점 가격을 기준으로 통일하려면 로드 중 공사가 끝나도 이탈 시점 관리 레벨이 남아 있어야 한다.

**저장 실패 후 경과 시간 중복을 정산 함수에서 재현했다.** 임시 저장 파일을 잠가 3,300초 정산에 실패시킨 뒤, 상점 등에서 영업이 계속되는 상황을 모의해 실제 시각과 방문 시계를 각각 60초 진행했다. 저장 잠금을 풀고 재시도했을 때 실제 경과는 3,360초, 게임의 누적 실시간은 3,420초였다. 실시간 영업을 직접 호출한 검사이므로 휴대폰에서 앱 전환과 저장 실패를 동시에 일으켜 확인하는 과정은 남아 있다.

**일반 사냥에서 장비 0개로 출발할 수 있었다.** Unity 플레이 모드에서 실제 사냥터의 지형·출현표로 별도 사냥 세션을 만들고, 모든 장비를 해제한 상태에서 출발 함수를 호출했다. 출발에 성공했고 손 도구만 선택된 채 장비 변경이 잠겼다. 제한 시간은 900초였다. 이 실험은 장비 검사 누락을 확인한 것으로, 보호소 동물을 실제로 분양하지는 않았다.

### 기존 검사

| 대상 | 확인 결과 |
| --- | --- |
| [동물원 종합](../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooLifeChecks.cs) | 통과. 9개 구역 373칸, 45개 사육장 연결·재접속, 상점·보관·첫 배치 보상, 방문객·VIP·매출, 사육사·돌봄·교대, 보호소와 저장 복구를 포함한다. |
| [사냥 편집 모드](../../Client/Assets/ProjectZ/Editor/Validation/Hunting/HuntingParityEditValidation.cs) | 통과. 로프 계산과 포획 프로필, 시계·아카이브 43개 검사, 총기 재고와 발사 간격을 확인했다. 별도 로프 제스처 8개 검사도 통과했다. |
| [동물 출현](../../Client/Assets/ProjectZ/Editor/Validation/Hunting/HuntingSeasonalSpawnValidation.cs) | 일반 사냥 48개와 첫 사냥 12개의 난수 시드에서 873개 검증을 통과했다. |
| [신규 계정 플레이 모드](../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooTutorialChecks.cs) | 통과. 환영 대화, 상점, 사육장 배치, 장비, 동굴 도주, 두 마리 포획·배치, 개체별 돌봄, 개장 버튼 활성화까지 검사했다. 동굴 재등장은 2.993초였다. |
| [개장 연출 플레이 모드](../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooOpeningTourChecks.cs) | 별도의 한 마리 보유 계정으로 통과. 개장 버튼, 폭죽, 여객선, 카메라 추적, 관람, 무료 먹이 체험과 저장을 확인했다. |

두 Unity 검사 프로세스 모두 종료 코드 0으로 끝났다. 두 실행에서 Unity 에디터 검색 인덱스 `UnityEditor.Search.SearchDatabase`의 `ArgumentOutOfRangeException`이 한 번씩 기록됐다. 사용자 계정과 게임 코드는 변경하지 않았다. Android 재빌드, 실기기 터치·발열·프레임 측정, 실제 결제 연동은 이번 검증에 포함하지 않았다.

### Unity 검사 로그 발췌

```text
Zoo life PASS | 142 profiles, 45 distinct species and models, new and legacy parks, placement, obstacles, save recovery, edits, income, shifts & hunt transfer
REVIEW_OFFLINE resume startLevel=1 level=2 visitors=52 tickets=5400 feed=0 elapsed=3300 gameDelta=3300
REVIEW_OFFLINE reload startLevel=1 level=2 visitors=52 tickets=5454 feed=22 elapsed=3300 gameDelta=3300
REVIEW_OFFLINE retry startLevel=1 level=1 visitors=50 tickets=5200 feed=0 elapsed=3360 gameDelta=3420
[Hunting][SeasonalSpawns] PASS 873 assertions across 48 seasonal and 12 first hunt seeds.
REVIEW_PROBE normalHunt first=False count=0 canStart=True started=True locked=True tool=Hand seconds=900
ZL_TUTORIAL emerged at 2.993 s
ZL_TUTORIAL PASS | welcome, shop, plot, travel, rope, cave, two captures, housing, pet and feed
REVIEW_RECOVERY test-valid.json recovered=False restore=Invalid layout edit Fixed
REVIEW_RECOVERY test-valid.json.bak recovered=False restore=OK
ZL_OPENING PASS | manual gate, fireworks, ferry, observation, free feeding, save
```
