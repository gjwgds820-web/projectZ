# NDS 원본 상위 갱신 순서와 같은 틱 경계

- 작성 역할: 프로그래머 / 독립 원본 검증
- 날짜: 2026-11-26
- 원본 SHA-256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`
- 실행 도구: `Document/Tools/verify_nds_common_order.py`
- 결과: `Document/Validation/NdsCommonOrder_2026-11-26.json`
- 고정 결과: **20개 사례 / 50프레임 / 211개 검사 통과, 실패 0**

## 검증 방식

부모 갱신 `0x0210EDFC`, 자식 AI 갱신 `0x0211097C`, 공통 FSM dispatcher `0x020435A8`, 실제 상태 1/6/8/9/10/11/15 콜백, 독·HP·허기 처리, 부모 타이머·흔들림 처리를 원본 ARM 명령으로 실행했습니다. 상태 결과를 직접 반환하도록 FSM을 대체하지 않았습니다. JSON에는 각 프레임의 전후 값과 호출·쓰기 순서가 남습니다.

화면·사운드·이펙트, 물리 이동, 맵 경계와 일부 외부 결과는 제어한 fixture입니다. 폭탄 종료 결과 helper는 idle1을 반환하고, 총 event46 helper는 호출 여부만 기록합니다. 따라서 이 자료는 **상위 실행 순서와 해당 경계의 상태 계약**을 증명하며, 총 피해량·폭탄 결과 확률·실제 렌더링·전체 게임의 실행을 증명하지 않습니다. ROM 코드는 저장하지 않았습니다.

## 확정된 순서

1. 부모의 대기 이벤트를 자식에게 전달합니다.
2. 자식 FSM이 현재 상태의 transition을 한 번 실행하고 필요하면 exit와 entry를 실행합니다.
3. **선택된 새 상태의 update를 같은 틱에 한 번 실행합니다. 새 상태의 transition까지 연속 실행하지 않습니다.**
4. 자식의 독·상태 공통 처리, 피로 clamp, 361틱 HP 회복, 허기 처리를 실행합니다.
5. 부모 공통 처리 `0x0210F288`에서 timer11C와 shake를 감소시킵니다.
6. 부모 FSM을 실행한 뒤 이펙트 갱신을 진행합니다.

부모 공통 처리가 부모 FSM보다 먼저라는 사실을 자식 AI FSM보다 먼저인 것으로 적용하면 안 됩니다. 원본의 자식 AI FSM은 이미 2~3단계에서 실행됐습니다.

## 경계별 계약

| 시작 조건 | 같은 틱 결과 | 다음 경계 |
|---|---|---|
| state8, HP0, recovery360 | HP0을 먼저 판단해 state10 entry(timer15), 이후 HP50 회복, 부모 감산 후 timer14 | 15번째 틱 말 state10/timer0, 16번째 틱 state11/READY1 |
| state8, HP1, poisonCounter179 | state8 update가 HP1을 본 뒤 독180에서 HP0 | 다음 틱 state10 진입 |
| state8, 독600/기간600, recovery360 | state8 update는 독 활성 상태를 봄. 이후 독 해제, HP1→51 | 다음 틱부터 해제 상태로 AI 갱신 |
| state8, poisonPending1, recovery360 | state8 update는 독 비활성 상태를 봄. 이후 독 발동, HP 회복 차단 | HP1 유지 |
| state11, HP499/max1000, recovery360 | common에서 HP549가 되지만 READY1 유지 | 다음 FSM 틱에 state1/READY0 |
| state10, timer0, saved11, 이미 HP500 | state11 entry로 READY1 | 다음 틱 state11 transition에서 state1/READY0 |
| state8, unmarked, event35 | state6 entry의 shake4가 같은 틱 부모 처리로 counter3 | 7번째 틱 말 shake0, 8번째 틱 state8 update 수행 |
| state6, shake0, HP0, recovery360 | state8 entry/update만 실행하고 HP50 회복 | 다음 틱 HP가 50이므로 state8 유지 |
| state6, shake0, HP0, recovery0 | 첫 틱 state8/HP0 | 둘째 틱 state10/timer14 |
| state15, phase4, HP0, outcome1 | state1 entry/update 실행. 회복이 예정돼 있다면 그 뒤 HP50 | HP0 자체가 READY를 만들지 않음 |
| state9, timer1 | state9 유지 후 부모가 timer0으로 감소 | 다음 틱 saved state8로 전이하고 즉시 state8 update |
| state9, timer1, event46 | event46 reaction helper 호출 후 부모 감산 | timer0으로 시작했다면 만료가 먼저라 helper 미호출 |
| state9 실제 entry, duration60 | 첫 부모 틱 종료 시 timer59 | 부모 감산 시점 확인 |

state11의 일반 복귀 임계값은 `HP >= 5 * trunc(maxHP / 10)`입니다(`0x021153B8..0x021153E0`). 단순한 실수 50%와 정수 경계가 다릅니다. maxHP999에서는 HP494가 READY를 유지하고 HP495부터 state1로 돌아갑니다. READY 해제는 원본 state11 exit `0x02115450..0x0211546C`에서 발생합니다.

## 통합 전달

이 계약과 파일 schema를 이동·FSM 통합 담당자, 총기 검증 담당자, 팀장에게 전달했습니다. 이 독립 작업에서는 Unity MCP, 운영 C# 코드, Editor 검증 코드를 수정하지 않았습니다. JSON의 PASS를 Unity 구현 일치 점수로 대체하지 않으며, 실제 구현의 동일 경계 검증은 통합 담당자가 별도로 수행해야 합니다.
