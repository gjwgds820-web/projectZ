# 동물원 운영 변경 검증

2026년 12월 28일에 Unity 6000.3.11f1 Windows 에디터에서 확인했습니다. 테스트 전용 저장 경로를 사용했습니다. [운영 규칙과 비용 설정](../../Design/ZooOperations.md)

## 검사 범위

4개 검사 경로에서 총 73개의 통과 기록이 남았습니다. 같은 이름으로 반복된 항목을 제외한 **64개 검사 항목이 통과**했습니다. 각 항목에는 여러 조건 비교가 포함됩니다.

| Unity 실행 메서드 | 확인한 동작 |
| --- | --- |
| [ZooLifeChecks.Run](../../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooLifeChecks.cs) | 등급별 입장료, 재화 차감과 환급, 직원과 사육장, 매점 상품과 위치별 입점가, 동물 건강·수면, 공동 부화 담당, 오프라인 운영, 이전 저장 복원 |
| [ZooTutorialChecks.Run](../../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooTutorialChecks.cs) | 첫 사냥 중간 저장과 재개, 손님 퇴장 평가, 운송료 부족으로 운항 중단, 재개 후 한 번만 결제, 두 번째 사냥 |
| [ZooTutorialChecks.RunWithShelter](../../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooTutorialChecks.cs) | 첫 개장, 첫 배와 입장 수수료, 만족도 화면, 동물 수송선 표시·거절, 사료 구매, 보호소 건설과 미납 정산 |
| [KeeperOfficeFlowChecks.Run](../../../Client/Assets/ProjectZ/Editor/Validation/Zoo/KeeperAutomationChecks.cs) | 개인실 준비, 채용, 외근과 업무석 복귀, 직원 상세, 휴가, 해고 취소와 확정 |

[운영 규칙 검사](../../../Client/Assets/ProjectZ/Editor/Validation/Zoo/ZooOperationsChecks.cs)는 각 수입원에서 1 G씩 100번 결제해 수수료 이월을 확인합니다. 출항, 직접 청소, 수송선 구매 중 저장에 실패했을 때 지갑과 상품이 함께 복구되는지도 확인합니다. 수송선 검사는 테스트 중에만 등장 확률을 100%로 올리고 종료 시 복구합니다. 기본 설정은 10%입니다.

## 플레이 화면

[손님 만족도와 수수료](GuestFeedback.png) · [동물 수송선](Transport.png) · [사료 구매 후](Care.png)

Unity 배치 에디터의 플레이 화면을 별도 렌더 타깃에 저장했습니다. 사료 구매 직후 왼쪽 위의 −100 G는 일시적인 차감 표시입니다. 수송선 화면은 테스트에서 게임 시각을 오전 8시로 옮겨 추첨한 다음 기존 시각으로 되돌려 촬영했습니다.

## 남은 기기 검증

- Android 실기기에서 화면 비율과 터치 영역, 프레임 속도, 발열을 확인해야 합니다.
- 모든 동물의 수송선 탑승 장면을 개별 비교하지는 않았습니다. 수송선 결제와 재접속은 저장 코드에서 검증했고 플레이 모드에서는 거절 경로를 확인했습니다.
- 확률과 가격은 동작 검증에 사용한 임시 수치입니다. 장기 경제 밸런스와 실제 플레이 분포는 검증 범위에 포함하지 않았습니다.
