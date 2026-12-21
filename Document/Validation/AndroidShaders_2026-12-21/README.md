# Android 셰이더 확인

Unity 6000.3.11f1에서 기존 0.1.2 테스트 APK와 0.1.3 테스트 APK의 빌드 로그를 대조했다. Unity의 셰이더 경고를 숨기거나 원본 에셋, 패키지, 패키지 캐시를 수정하는 동작은 없다.

| 빌드 | 셰이더 경고 | 셰이더 오류 | 기타 경고 | APK 크기 |
| --- | ---: | ---: | ---: | ---: |
| 0.1.2 TEST | 970 | 0 | 1 | 192,843,205바이트 |
| 0.1.3 TEST | 0 | 0 | 1 | 191,240,865바이트 |

기타 경고는 크래시 보고서에서 호출 경로를 해석하기 위한 Android 디버그 심볼 권장 설정이다. 0.1.3은 버전 코드 4이며 이전 APK와 패키지 이름 및 서명 인증서가 같다. 좌우 가로 화면, ARM64와 16KB 정렬을 확인했다.

## 경고가 발생한 위치

| 출처 | 기존 경고 수 | Android에서 적용한 조건 |
| --- | ---: | --- |
| Sentis 2.6.1의 ConvGeneric | 920 | 출력 채널 수가 64인 전치 커널 5개에서 그룹 나눗수가 1인 조합만 제외한다. 비그룹 연산과 나눗수가 64인 조합은 유지한다. |
| Sentis 2.6.1의 픽셀 연산 6종 | 50 | 모델 파일이나 추론 엔진을 참조하는 플레이어 코드가 없을 때만 대상 연산의 컴파일을 건너뛴다. |
| 동물·방문객·물·유리·지형 등 게임 화면 | 0 | 기존 게임 셰이더는 모두 유지한다. |

경고 920건은 지원하지 않는 조합을 패키지가 반복해서 알린 횟수다. Android에서 ConvGeneric의 실제 컴파일 조합은 408개에서 368개가 됐다. 제외한 40개는 전치 커널 5개와 두 개의 독립적인 선택 키워드, 그래픽 API 2개의 조합이다.

픽셀 연산은 ConvTranspose, GridSample, Pad, ScatterElements, ScatterND, SliceSet이다. 기존 로그에는 정수 부호 불일치 30건, 정수 나머지 연산 14건, 정수 나눗셈 4건, 중첩 반복문 변수 이름 충돌 2건이 있었다. 패키지 원본의 경고는 해당 연산을 다시 컴파일하면 나타날 수 있다.

[Android 전처리 코드](../../../Client/Assets/ProjectZ/Editor/ProjectZAndroidShaders.cs)는 Unity의 [컴퓨트 셰이더 콜백](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Build.IPreprocessComputeShaders.OnProcessComputeShader.html)과 [그래픽 셰이더 콜백](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Build.IPreprocessShaders.OnProcessShader.html)을 사용한다. 두 규칙은 패키지 버전과 경로가 맞을 때만 동작한다. Unity 프로젝트에서 `.onnx` 또는 `.sentis` 모델을 감지하거나 다른 플레이어 어셈블리가 `Unity.InferenceEngine`을 참조하면 픽셀 연산을 유지한다. 의존성 확인 실패 시에도 유지한다. 나중에 외부에서 모델을 내려받거나 리플렉션으로 추론 엔진을 호출할 경우에는 이 자동 판정이 가능한지 먼저 확인한다.

## 실제 게임 화면

방문객 발밑 그림자는 [투명 재질](../../../Client/Assets/ProjectZ/Resources/ZooGuestShadow.mat)을 직접 참조하도록 변경했다. 런타임에만 투명 키워드를 켜면 빌드에서 필요한 조합이 빠질 수 있다. 그림자 색, 알파 0.28, 기존 블렌딩과 인스턴싱은 유지했다.

| 셰이더 | 이전 OpenGL ES 3 / Vulkan | 변경 후 OpenGL ES 3 / Vulkan |
| --- | ---: | ---: |
| ProjectZ/Zoo/ExhibitGlass | 1 / 1 | 1 / 1 |
| ProjectZ/Curved World/Lit | 16 / 16 | 16 / 16 |
| Shader Graphs/SoftSurfaceGraph | 9 / 9 | 9 / 9 |
| Universal Render Pipeline/Unlit | 8 / 8 | 20 / 20 |
| ProjectZ/Zoo/HexSea | 1 / 1 | 1 / 1 |
| Universal Render Pipeline/Lit | 32 / 32 | 32 / 32 |
| ProjectZ/Curved World/Water | 2 / 2 | 2 / 2 |

표의 수치는 Unity 빌드 로그의 직렬화된 내부 프로그램 수다. 기기별 실제 화면과 프레임 속도는 실기기 확인이 필요하다.

## 검증 방법

- **Tools → Project Z → Map → Validate Zoo Models**에서 45종의 서로 다른 프리팹, 거리별 메시 180개, 재질과 애니메이션, 방문객 그림자를 확인한다.
- **HuntingGround**를 열고 **Tools → Project Z → Rendering → Water → Validate Both Versions**를 실행한다. 물 표현 두 가지에서 이동 경로 표본 29,282개와 동물 출현 계획 20개를 확인했다.
- **Project Z → Build → Android 테스트 APK**로 제작한다. 빌드 로그에서 `Shader warning`, `Shader error`, `[Project Z] Android Sentis` 및 게임 셰이더의 `Serialized binary data` 구간을 확인한다.
- Unity 에디터에서 3개 씬이 참조하는 재질 파일 93개와 플레이 모드의 활성 재질을 확인했다. 아래 화면은 임시 계정으로 1600 × 900 크기에서 렌더링했다.

[동물원](ShaderPark.png) · [사육장 유리](ShaderGlass.png) · [방문객 그림자](ShaderVisitors.png) · [상점](ShaderShop.png) · [사냥터 근접](ShaderField0.png) · [사냥터 전경](ShaderFieldWide.png) · [귀환](ShaderReturn.png)

사냥터는 게임 카메라의 월드 렌더를 캡처해 화면 위에 겹치는 조작 버튼은 생략했다. 동물 근접 3개 화면을 포함한 9장 모두 셰이더 오류 표시색에 해당하는 픽셀이 없었다. 이 검사는 Android 실기기 렌더링을 포함하지 않는다.

[빌드 로그 및 에디터 검증 발췌](checks.txt) · [테스트 APK 만드는 방법](../../Guides/AndroidTestBuild.md)
