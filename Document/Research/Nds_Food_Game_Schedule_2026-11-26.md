# Main creature food / animation schedule — 2026-11-26

프로그래머 원본 조사입니다. ROM SHA256은 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`이며 ROM 데이터는 복제하지 않았습니다.

## 결과

메인 동물은 **actor FSM을 먼저 실행하고, 그 뒤 애니메이션을 진행**합니다. 화면 밖에서도 메인 동물 애니메이션은 진행합니다. 부가 효과의 공용 렌더 함수 `0x021211CC`에 있는 viewport 정지 조건을 메인 동물에게 적용하면 안 됩니다.

| 원본 주소 | 실제 연결과 순서 |
| --- | --- |
| `0x02063BC0..3BC8` → `0x0210EEC4..EEDC` | type2 creature record의 +0x704가 hunting parent이며, parent+0x34는 record+4인 메인 sprite |
| `0x02120C64..0C70` | hunting update가 manager `0x02064FC8`을 r1=1로 호출 |
| `0x02064FC8..500C` | 32개 record slot을 순서대로 검사해 `0x02064100` 호출 |
| `0x020641F0..41FC` | type2 record의 parent vtable+0xC 호출: `0x0210EDFC` → inner actor FSM |
| `0x02064300..4314` | 위 actor 호출 이후 record+4 메인 sprite를 `0x02065A04`로 전달 |
| `0x02065A3C..5A4C` | update flag가 있으면 `0x02046E9C` → `0x0202EEDC` → SDK `0x0202D61C`로 애니메이션 진행 |
| `0x02065A60..5AAC` | 애니메이션 진행 **후** viewport 경계 판정. 화면 밖이면 draw copy만 생략 |
| `0x02113BBC..3BC4` | actor state5는 SDK `0x0202D7F8`로 현재 frame index를 읽고 bite latch를 처리 |

## 실제 원본 실행 결과

`verify_nds_food_schedule.py`는 실제 manager, creature wrapper, parent, actor state5 handler, SDK frame getter/animation, viewport 분기를 함께 실행했습니다. 4개 duration 패턴 × visible/offscreen, 각300 game updates로 **8개 사례 / 2,173,456개 ARM 명령**을 실행했습니다.

초기 조건은 이미 state5, frame0, animation counter0입니다. 아래 update 번호는 그 초기 상태 이후 첫 manager 호출을1로 센 값입니다.

| Duration | Bite game updates | 화면 밖 결과 |
| --- | --- | --- |
| [25,31] | 26,82,138,194,250 | 동일 |
| [31,31] | 32,94,156,218,280 | 동일 |
| [31,37] | 32,100,168,236 | 동일 |
| [31] | 없음 | 동일 |

25번째 SDK animation update가 frame1로 바꾸고, 다음26번째 actor FSM이 이를 읽습니다. 단순히 animation을 먼저 진행한 뒤 같은 업데이트에서 bite하면 한 업데이트 빠릅니다. 실제 state5 진입 tick을0으로 셀지1로 셀지는 별도로 명시해야 합니다. 이 fixture는 state5 진입 transition/asset 선택 전체를 재현했다고 주장하지 않습니다.

원본 main sprite의 draw copy는 visible에서300회, offscreen에서0회였지만 animation frame과 bite 결과는 같았습니다. sprite bounds와 draw copy/cell upload는 통제한 callback입니다. 실제 NANR 이미지·cell 데이터를 실행하거나 전체 하드웨어 에뮬레이션을 수행하지 않았습니다. common 상태/이동의 일부 callback은 기존 bounded common-order fixture를 사용합니다.

산출물: `Document/Validation/Nds_Food_Schedule_2026-11-26.json`. 런타임 또는 에디터 코드는 이 조사에서 변경하지 않았으며 Unity 실제 플레이 PASS도 아닙니다.


## Revision 9: actual state2 arrival entry

The oracle now covers 16 cases and 4,348,352 original ARM instructions. Eight cases start in state5/frame0/counter0; eight start in state2 at the food approach point. Actual transition2113158, exit2113494, entry2113EE4 and update2113F3C execute, followed by the same manager update SDK animation step. Asset selection210F5E8 is a controlled clock reset, not a reproduction of ROM asset loading. Entry is update1; first bite is update26 (25 following updates), then82/138. Offscreen results match. Production NewMeal must advance once on its creation update, then consume the previous frame before advancing on later updates.
