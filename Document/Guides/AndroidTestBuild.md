# Project Z Android 테스트 APK

Unity Hub에서 [Client](../../Client/)를 Unity 6000.3.11f1로 연다. Android Build Support와 하위 모듈 Android SDK & NDK Tools, OpenJDK가 필요하다.

## 테스트 APK 만들기

1. 플레이 모드를 종료하고 상단 **Project Z → Build → Android 테스트 APK**를 선택한다.
2. 빌드 파일명과 앱 표시 이름, 버전, 버전 코드를 확인한다.
3. **APK 빌드**를 누른다. 다른 플랫폼에서 시작하면 **Android 전환 후 빌드**를 선택한다. 플랫폼 전환 중에는 창을 열어 둔다. 전환 뒤에도 Android가 활성 플랫폼으로 유지된다.
4. 완료 창의 **파일 보기**로 APK를 확인한다. 나중에는 **Project Z → Build → 빌드 폴더 열기**를 사용한다.

| 입력 항목 | 용도 |
| --- | --- |
| 빌드 파일명 | 한글과 공백을 쓸 수 있다. 확장자 `.apk`는 생략할 수 있다. 같은 파일이 있으면 덮어쓰기 전에 확인한다. **자동 이름**을 누르면 버전과 버전 코드에 맞춰 파일명을 다시 만든다. |
| 앱 표시 이름 | 휴대폰에 보이는 이름이다. 기본값은 `Project Z`다. |
| 버전 | 창을 새로 열 때마다 **Project Settings → Player → Version** 값을 불러옵니다. 창에서 직접 바꾼 버전은 이번 APK에만 적용됩니다. 이후 빌드의 기본 버전을 바꾸려면 프로젝트 설정에서 Version을 변경하세요. |
| 버전 코드 | 이 PC에서 마지막으로 빌드에 성공한 코드와 Android 설정값 중 큰 값에 1을 더해 제안합니다. 저장된 이력이 없으면 이전 코드로 2를 사용합니다. 다른 PC에서 빌드할 때는 설치된 버전 코드를 확인하세요. |

결과물은 `Client/Builds/Android/`에 저장한다. 빌드 파일명이나 앱 이름을 바꿔도 패키지 이름은 `com.projectz.zoo`로 고정한다. 기본 디버그 키로 서명하므로 이전 앱에 업데이트하려면 같은 서명 키를 사용해야 한다.

## 빌드 범위

- Unity의 [Android 빌드 파이프라인](https://docs.unity3d.com/6000.3/Documentation/Manual/android-BuildProcess.html)으로 ARM64, IL2CPP, 좌우 가로 방향의 단일 APK를 만든다.
- [빌드 코드](../../Client/Assets/ProjectZ/Editor/ProjectZAndroidBuild.cs)의 씬 목록은 ZooMain, HuntingGround, ZooShop 순서다. SampleScene은 프로젝트에 남겨 둔다. 일반 Build Profiles의 씬 목록도 유지한다. 게임에 새 씬을 추가하면 이 목록도 갱신한다.
- 테스트 충전용 기호 `PROJECTZ_TEST_TOPUPS`는 이 빌드에만 전달한다. 첫 초원을 배치한 뒤 **상점 → 유료재화 → 다이아**에서 확인한다. 공개 배포에는 이 APK를 쓰지 않는다.
- 앱 이름, 버전, 서명 방식, 화면 방향 등 임시로 변경한 설정은 성공, 실패, 취소 시 원래 값으로 복원한다. **Project Z → 계정 초기화**는 별도 기능이다. 빌드는 계정을 초기화하지 않는다.
- 기존 테이블, 맵, 동물 검증 메뉴는 **Tools → Project Z**에 있다.

## 사용하지 않는 에셋 확인

빌드 후 `Client/Builds/Android/Reports/<빌드 파일명>.txt`를 연다. 첫 줄은 디스크에 저장한 APK 크기다. 그 아래에는 Unity가 패킹한 에셋을 원본 경로별로 합산한 압축 전 크기가 큰 순서대로 나온다. StreamingAssets는 하단에 원본 파일 크기를 별도 표시한다. 에셋 크기를 더해도 압축된 APK 크기와는 다르다. 네이티브 라이브러리 등 모든 APK 구성 요소가 이 에셋 목록에 나타나지는 않는다.

1. [Unity 빌드 용량 안내](https://docs.unity3d.com/6000.3/Documentation/Manual/ReducingFilesize.html)에 따라 일반 에셋은 빌드 씬과 그 의존성부터 확인한다. 프로젝트에 남아 있는 미참조 모델을 무작정 삭제할 필요는 없다.
2. `Resources` 아래 파일은 직접 연결되지 않아도 포함된다. Project Z는 상점 상품 코드로 이미지 경로를 조합하며 가구, 동물, 사냥 테이블 등을 실행 중에 읽는다. 코드 검색만으로 미사용을 판정하지 않는다. 패키지가 제공하는 Resources도 확인한다.
3. [StreamingAssets](https://docs.unity3d.com/6000.3/Documentation/Manual/StreamingAssets.html)에는 필요한 원본 파일만 둔다. 현재 포함한 나눔고딕의 라이선스는 글꼴과 함께 보존한다.
4. 미사용으로 확인한 후보는 Unity Project 창에서 Resources와 StreamingAssets 밖의 일반 보관 폴더로 옮긴다. 씬이나 다른 에셋이 참조하면 이동 후에도 빌드에 남는다. 외부 패키지는 의존성을 먼저 확인한다.
5. 같은 설정으로 다시 빌드해 보고서와 APK 크기를 비교한다. 동물원, 상점, 사냥터와 기존 저장 불러오기를 확인한 뒤 정리 여부를 결정한다. 이 빌드 도구는 에셋을 자동 삭제하거나 옮기지 않는다.
