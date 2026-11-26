# R8 관성 기준 벡터 동적 쓰기 추적 — 2026-11-26

기획자 독립 QA 조사입니다. **완료한 원본 manager/parent 60개 사례, 1,020프레임에서는 inner+0x6C/+0x70/+0x74에 쓰기가 없었습니다. 실제 이동 좌표는 변했습니다. 이 필드를 직전프레임 위치로 갱신한다는 근거는 발견하지 못했습니다.**

원본 초기화의0 저장3개는 같은 watch가 잡았으므로 단순히 감시 기능이 동작하지 않은 결과가 아닙니다. 다만 모든 게임 실행 경로의 쓰기 부재를 증명한 것은 아닙니다. 생산 C#과 Unity는 수정하거나 실행하지 않았습니다.

## 감시 주소와 실행 경로

- `INNER = parent + 0x73C`
- 감시: `INNER+0x6C`, `+0x70`, `+0x74` = parent+0x7A8/+0x7AC/+0x7B0
- 실제 위치: inner+0x40이 가리키는 VIS의+0x24/+0x28/+0x2C
- 양성 대조군: 원본 initializer `0x0211083C`, `0x02110840`, `0x02110844`의0 쓰기를 실제 실행해3개 모두 감지했습니다.

두 가지 경로를 실행했습니다.

1. 원본 parent `0x0210EDFC` → child `0x0211097C` → generic FSM → 상태 콜백 → common 처리.
2. 원본 manager `0x02064FC8` → object `0x02064100` → mode2의+0x704 vtable → 위 parent/child 전체.

기존 CommonArm에서 기록용 no-op이었던 movement `0x02110E54`를 실제 ARM 실행으로 바꿨습니다. 그 하위 `0x02112044`, `0x0211246C`, `0x0211249C`와 SDK 벡터 연산도 실행합니다. walk/fast/flee 사례는 실제 VIS 위치가 변했는지 별도 assert합니다.

## 사례와 결과

| 축 | 값 |
|---|---|
| 진입 경로 | parent 직접 / manager 전체 |
| 저장 벡터 초기값 | `(0,0,0)` / `(13,-7,2)` pixels의Q12 sentinel |
| 초기 inner 상태 | 1,2,3,4,6,8,9,10,11,15,17,18,19 |
| 별도 입력 | state8에서 release18 / break20 |
| 각 사례 | 연속17프레임 |
| 완료 | 60사례 / 1,020프레임 |
| 감시 필드 쓰기 | 0회 |
| 원본 initializer 양성 대조 | 3회 모두감지 |

0으로 시작한 값은0으로, sentinel로 시작한 값은 sentinel로 남았습니다. 반면 방향+0x60/+0x64/+0x68 및 실제VIS위치의 쓰기는 기록됐습니다. 따라서 정상 이동·parent/common 갱신이 이 저장 벡터를 매프레임 현재 위치로 복사한다는 주장은 이 증거와 맞지 않습니다.

## 명시한 통제 조건과 한계

terrain 조회`0x0207BE18`은 일반땅0, map크기 getter는256으로 고정했습니다. sprite/audio/effect callback과 일부 RNG/outcome 입력은 기존 CommonArm의 통제 조건을 유지합니다. 기존 객체1개의 mode2 연결과 렌더/표시 플래그, 초기 상태·위치·목표·입력을 fixture가 제공합니다.

다른 부모 mode, 이번에 실행하지 않은 상태·이벤트, 특수 renderer/visibility 분기, 맵 밖·사회행동, 다른 런타임 alias writer 및 실기 플레이는 포함하지 않았습니다. 실제 원본 맵 전체나 전체 게임을 에뮬레이트했다고 표현하면 안 됩니다.

정적 담당의 “직접 쓰기는 initializer0만 확인, movement의 벡터 출력은+0x60 쪽” 결과와 이번 동적 관측은 일치합니다. **현재 확인된 경로에 맞추려면 원본이 실제 저장하는 기준 벡터를 별도 상태로 보존해야 하며, 편의상 직전프레임 위치를 넣어 원본과 같다고 주장하면 안 됩니다.** 이것이 전역적인 상수0임을 확정하는 것은 별도 범위입니다.

## 재현

```powershell
& 'C:\Users\PC1\.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe' -I -S 'Document/Tools/verify_nds_recoil_origin_watch.py' 'C:/Users/PC1/Desktop/3150 Digimon Championship (KS).nds'
```

- 도구: `Document/Tools/verify_nds_recoil_origin_watch.py`
- 원본 해시·각프레임·실제callee·쓰기PC·통제조건: `Document/Validation/Nds_Recoil_Origin_Watch_2026-11-26.json`
- 본 검사는 R8의 근거를 보강하며, 새 ProjectZ 구현의 실제 Unity 합격이나 점수는 별도 실행 후 판정합니다.
