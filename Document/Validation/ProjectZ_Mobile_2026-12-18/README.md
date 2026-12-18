# Project Z 안드로이드 테스트 · 2026년 12월 18일

## APK 확인

- Unity Android 빌드 결과는 성공, 오류 0건과 경고 971건이다. 같은 빌드 로그의 셰이더 경고 970건은 Unity AI 추론 패키지에서 나왔다.
- 설치 파일은 [Project Z 0.1.1 TEST](../../../Client/Builds/Android/ProjectZ-0.1.1-TEST-arm64-20261218.apk)이며 크기는 192,132,801바이트다. 설치 대상은 ARM64, 최소 Android API 25다.
- APK의 매니페스트에서 시작 액티비티의 방향이 기존 `fullUser`(13)에서 `userLandscape`(11)로 변경된 것을 확인했다. 패키지 이름은 `com.projectz.zoo`, 버전 코드는 2다.
- APK 서명과 16KB 정렬 검사를 통과했다. 이전 APK와 서명 인증서가 같고, Gradle 결과물과 Unity 출력 및 전달 파일의 SHA-256이 모두 일치했다.

## 화면 방향과 충전

- 세로와 뒤집힌 세로를 해제하고 왼쪽과 오른쪽 가로만 허용했다.
- Unity 6000.3.11f1의 Android 빌드에서 `BuildPlayerOptions.extraScriptingDefines`에 `PROJECTZ_TEST_TOPUPS`를 지정했다. 프로파일러를 연결하지 않아도 테스트 충전을 쓸 수 있다. 일반 배포 빌드에는 이 기호를 지정하지 않는다.
- Android 플레이어 어셈블리의 `ZooStore.TestTopUps` 반환값과 `TestDiamonds` 지급 처리를 검사했다. 별도 저장 경로를 사용한 Unity 동물원 회귀 검사에서 30·100·300개 충전 후 잔액 430개, 골드 불변, 재접속 복원과 저장 실패 복구를 확인했다.

## 멀리 있는 동물이 사라지던 문제

45종의 원본 모델은 화면 높이의 5% 아래에서 마지막 메시까지 숨겼다. 두 씬이 공통으로 사용하는 `WildlifeCatalog.Binding.CreateModel`에서 생성된 인스턴스의 마지막 LOD 임계값만 0으로 설정한다. 근거리 단계와 원본 프리팹, 은신처의 강제 숨김은 유지했다.

Unity 에디터의 모바일 품질 설정에서 카메라 앞에 동물 45종을 9열 5행으로 놓고 각 칸에 동물 픽셀이 그려졌는지 검사했다. 아래 사진은 비교용 렌더 화면이다. Windows D3D11, 1620×900, LOD Bias 1 환경에서 검사했다.

| 직교 카메라 크기 | 수정 전 | 수정 후 |
| --- | --- | --- |
| 22 · 사냥터 최대 축소 | [12종](AnimalLod_old22.png) | [45종](AnimalLod_new22.png) |
| 66 · 동물원 전체 보기 | [0종](AnimalLod_old66.png) | [45종](AnimalLod_new66.png) |

실제 안드로이드 단말에서의 화면 회전, 터치, 프레임률과 기기별 그래픽 드라이버 동작은 이번 에디터 검사 범위에 포함되지 않았다.
