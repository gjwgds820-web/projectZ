# NDS 표식 반응과 포인터 반발 검증 — 2026-11-26

프로그래머의 원본 검증 기록입니다. 사용한 사용자 YDIK ROM SHA256은 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`입니다. ROM 바이트는 저장소에 복제하지 않았습니다.

## 확인 규칙

| 원본 주소 | 규칙 |
| --- | --- |
| `0x02114044` / `0x0210F704` | state6 진입 시 shake 진폭4, 감소단위1, counter4 |
| `0x0210F558..5B0` | parent tick에 counter 감소. 4틱 뒤 진폭2·counter2, 2틱 뒤1·1, 1틱 뒤0. 총7회 |
| `0x02113F44` | shake 만료를 이벤트보다 먼저 검사해 저장 상태(일반 표식은8)로 복귀. 활성 중53/58/55만 조회하고 총46·당기기17·버티기19는 조회하지 않음 |
| `0x02114080` | state7은35 표식이면6→8, 폭탄53/58·장비55 확인 후 목표 도달이면idle1. 총46·재포인터16은 조회하지 않음 |
| `0x021141F4` | state7 이동 인자1은 **이동 모드1**이며 고정1px 속도가 아님. 매 native tick 피로1 감소(0 하한) |
| `0x0211149C..15D0` | mode1 이동은 종별 Q12 기본속도×2. 버티기flag가1이면 결과를2로 나눔. mode2만 고정3px |
| `0x02111EFC` | 현재/목표 X,Y를 각각 Q12에서 산술 시프트한 뒤 거리제곱이25 미만이면 도달 |
| `0x02111AD4` | 포인터 반발 강도0/1/2는 반경40/80/256px. drowsy는 강도1 감소(0 하한). 거리strict<반경이면 목표=current+normalize(current−pointer)×(반경−거리), 결과state2/3/7 |
| `0x021138C0..F0` | 자연 수면의 event16은 거리 확인 전 피로를 `7*floor(max/10)` 이하로 제한 |

표식event35는 state1/2/3/4/5/7/8/9/13/14/17/18/19에서 조회합니다. event16은 state1/2/3/4/5에서만 조회합니다. 별도20개 함수의 handler 표는 정적 조회 근거이며, 전체 실행 경로 검증을 대체하지 않습니다.

## 스케줄과 표식 시점

원본 generic FSM `0x020435A8`은 transition→exit/entry→새 상태 update를 같은 tick에 실행합니다. 별도 common-order 검증이 실제 parent를 실행해 확인한 순서는 actor FSM→actor 독·HP 공통→parent shake 감소입니다. 따라서 표식 수신 tick 종료 때 이미 counter3, height3px입니다. 진입 tick을 포함해7번의 parent 감소가 끝나면 진폭0이 되지만 logical state6은 다음 actor transition까지 남습니다. raw release 이후 **1회 수신 tick + 7회 추가 tick**이 끝나야 state8입니다. 진폭0이 된 프레임에 총을 수락해서는 안 됩니다.

## 컨트롤러와 actor 분리

표식 수신은 parent+0x118을 즉시 설정합니다. 이후 state6 반응 동안 로프 controller는 유지되므로 내구도와 HP 계산이 계속됩니다. `0x0211865C/86B4`는 상태 검사 없는 HP 감소 `0x0210F968`을 직접 호출합니다. 강한 당기기의 위치 이동은 controller가 목표를 저장하고 event17을 보내 actor가 처리하므로 state6에서는 무시됩니다. controller 전체를7틱 정지시키면 원본과 다릅니다.

state8 event19의 RNG 호출 `0x021142A8/42C4`와 brace counter 감소 `0x021142FC..432C`는 state6/7에서 실행되지 않습니다. 기존 버티기 flag/counter는 지우지 않으며, state9의 반복 표식35도 이 값을 보존합니다. state8의35는 기존 표식flag가0일 때만 state6으로 전환하며, 이미 표식된 state8은35를 무시합니다. 초기 oracle은 표식flag0인 state8을 검증했고, 실제 반복 표식 fixture는 이번 조건 확인에 따라 실제 gun으로 state9에 진입한 뒤35를 보내도록 바로잡았습니다. 로프 controller `0x021186C4`가 기존 flag를 읽으므로 버티기의 추가 내구도 소비는 지속됩니다. 신규 RNG와 counter 갱신만 정지해야 합니다.

## 재현 및 범위

- `Document/Tools/verify_nds_touch_reaction.py <ROM>` → `Document/Validation/NdsTouchReaction_2026-11-26.json`
- 원본 event16 목표2,232개, state6/7 전환144개, mode1 속도90개, 도달 판정216개, state6 shake,20개 handler 조회표, 기존brace 보존·신규RNG0·직접HP 감소: **266,810개 ARM 명령** 실행
- `Document/Tools/validate_nds_touch_reaction.py`: 실제 `NdsTouchReaction.cs`를 컴파일해 원본 결과와 비교, **7,164개 assertion 통과**
- 실제 SDK 거리·normalize·add/sub 명령을 실행했습니다. DIV/SQRT 주변장치와 정확한 float 기본 변환·연산은 모델링했습니다. 이벤트·범위·필드 결과 callback은 통제하며, 애니메이션 기록·안전한 이동환경은 대역으로 구성했습니다.
- `HuntingTouchInputValidation.ValidatePlay()`는 raw pointer→queued35→실제 actor 수신/7틱 반응, retouch/HP/내구도, brace/RNG 유지, gun46 거부/복귀, 빈 원 strength1 및 성공한 원의 주변 strength2, state7 이동·도달을 실제 Unity 경로로 검증합니다. 실행 결과는 `HuntingTouchInput_Runtime_Validation.txt`에 runtime/editor MVID와 함께 기록합니다.
- 순수 검증 성공은 전체 하드웨어 에뮬레이션이나 Unity 실제 입력 성공을 의미하지 않습니다. 최신 Unity 보고서의 PASS 여부를 별도로 확인해야 합니다. 3D 지형·장애물 경로는 NDS 픽셀 화면과 다른 어댑터입니다.


## Revision9 state8 entry brace reset

The actual original entry2114874 executes after the preserved state9->6 brace trace. It clears actor+1B0 counter and parent+4FC flag to0 without RNG. The revised original oracle passes 266831 ARM instructions; existing7164 managed helper assertions remain separate because state8 entry is owned by the Agent. Actual Unity fixture now asserts brace preservation during6 and zero on expiry entry8, rather than incorrectly preserving brace after8 entry.
