# NDS 사냥 시계 변환 추가 검증 — 2026-11-26

프로그래머 근거 검증입니다. 실제 ROM의 시계 갱신 명령을 읽고 제한된 ARM 해석기로 실행했습니다. **하루 600초는 명시적인 60 Hz 기준에서 원본과 대응합니다. raw interval 400만으로 576초로 바꾸면 원본의 프레임별 정수 절삭을 놓칩니다.** 실제 DS의 인터럽트 타이밍·부하에 따른 벽시계 시간까지 정확히 600.000초라고 주장하지 않습니다.

## 원본 및 재현

- 한국판 YDIK SHA-256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.
- 실행 도구: `Document/Tools/verify_nds_clock.py <사용자 ROM 경로>`.
- 결과: `Document/Validation/Nds_Clock_2026-11-26.json`.
- 라이브 Unity나 런타임 코드는 이 조사에서 변경하지 않았습니다. 원본 파일·에셋을 저장소에 복사하지 않았습니다.

## 확인한 실제 호출 경로

| 위치 | 확인 내용 |
| --- | --- |
| `0x02097E60..0x02097EB8` | 달력 초기화. 4계절·계절 8일·24시간·60분 상수로 상태 구성. `0x020C7F7C`의 400을 clock `+0x18`에 저장 |
| `0x020088C8..0x020088E4` | timer0 제어 레지스터 `0x04000102`에 `0xC1` 기록. 활성/인터럽트 및 /64 분주 |
| `0x02008988..0x02008A18` | timer0 카운터와 소프트웨어 오버플로를 합쳐 64비트 tick 반환 |
| `0x020C7F54` | 상태 vtable의 update 함수가 `0x0207A428` |
| `0x02042C70..0x02042CC0` | update virtual call 후 `0x02008F8C`를 호출하는 반복 루프 |
| `0x02008F8C..0x02008FA4` | 다음 IRQ mask 1을 기다리는 호출. 첫 실행은 prime timestamp만 기록 |
| `0x0207A448` | clock update `0x0207AE48` 호출 |
| `0x0207AED4..0x0207AEE4` | tick 차이를 64배 하여 `33514`로 정수 나눗셈 |
| `0x0207AEEC..0x0207AF54` | 위 변환 결과를 정수 carry에 더하고 400으로 나눈 몫만 게임 분에 추가. 나머지는 다음 호출에 보존 |

공개 하드웨어 API의 [libnds timers.h](https://github.com/devkitPro/libnds/blob/master/include/nds/timers.h)는 timer 입력 주파수를 33.513982 MHz로 설명합니다. [BlocksDS libnds timers.h](https://blocksds.skylyrac.net/libnds/timers_8h.html)의 제어값 정의에서 /64는 1, enable은 bit7입니다. 이는 ROM의 레지스터 설정과 변환식 해석을 뒷받침하는 보조 근거입니다. 원본 게임의 동작 근거는 위 ROM 명령입니다.

## 왜 400 × 1440 = 576초로 계산하면 틀리는가

원본은 다음 순서를 수행합니다.

```text
elapsed = floor((deltaHardwareTicks * 64) / 33514)
carry += elapsed
gameMinutes += floor(carry / 400)
carry %= 400
```

`elapsed`의 소수 부분은 매 호출 버려집니다. 기준 스케줄러를 초당 60회로 설정하면 한 호출의 약 16.67ms가 16으로 변환됩니다. 25회 누적하면 400이 되어 게임 1분이 흐릅니다. 따라서 게임 24시간은 36,000번 갱신이며, 명시한 60 Hz 기준으로 600초입니다. 시작 직후 timestamp를 처음 기록하는 한 번의 호출은 별도입니다.

600초는 전체 하루의 기준 환산값입니다. 실제 사냥은 8게임시간 또는 22시 마감 중 먼저 오는 시점에 종료합니다. 정오부터 20시까지의 480게임분은 이 기준에서 12,000번 갱신, 200초입니다.

## 실행 결과

- 14개 명령/상수 가드 통과.
- **1,224개 clock 입력 조합**을 실제 ARM 명령으로 실행하여 별도 수식과 비교: 작은 tick/밀리초 경계, 400 carry 경계, 32비트 저위 카운터 넘김, 정지/일시정지, 22시 마감, 누적 연도 래핑, 수동 가산.
- **12,000회 실제 ARM clock 갱신**: nominal 60 Hz에서 정오→20시 480분을 정확히 200초에 진행. 하루 환산 600초.
- 분수 밀리초를 carry하는 대체식이나 400ms/분의 연속식으로 검증을 대체하지 않았습니다.

OS tick 읽기, SDK 나눗셈, 시각 getter, 정지 helper는 읽은 계약에 따른 수학/상태 대역입니다. 게임 시계의 해당 ARM 함수는 실제 명령을 실행했습니다. 전체 CPU/PPU·인터럽트 전달·그림·세이브·Unity는 이 도구의 범위 밖입니다.

## 조사 당시 ProjectZ와 판정 범위

`HuntingSessionTimeline.Advance()`와 `HuntingDayNightCycle.dayLengthSeconds=600`은 위 **nominal 60 Hz 매핑**과 맞습니다. 지원하는 PC 프레임률에서도 연속 `deltaTime` 변환으로 같은 하루 길이를 유지합니다. 장시간 hitch가 생겼을 때 원본의 매 호출 정수 절삭·첫 prime 호출 지연까지 비트 단위로 동일하다고 판정하지 않습니다.

따라서 불명확하던 interval400의 단위와 600초 기준의 근거는 보완됐습니다. 원본 하드웨어의 정확한 벽시계 시간·지연/프레임률별 quantization까지 평가하려면 실제 디바이스 또는 전체 에뮬레이터 trace와 비교해야 합니다. 그 미확인 항목을 삭제하거나 이미 검증했다고 처리하지 않습니다.

## 명목 60 Hz와 실제 표시주기 구분

GBATEK 원 연구 문서의 [DS Display Dimensions / Timings](https://mgba-emu.github.io/gbatek/#ds-display-dimensions--timings)는 버스 주파수 33,513,982 Hz, dot당 6cycle, 한 줄 355dot, 한 프레임 263줄을 제시합니다. 원 저자 사이트가 조회 시간 초과되어 mGBA 유지본에서 해당 원문을 확인했습니다. 이를 사용한 계산은 실기 측정값이 아니라 표준 표시주기 모델입니다.

| 기준 | 8게임시간 | 24게임시간 환산 | 검증 의미 |
| --- | ---: | ---: | --- |
| 명목 60 Hz | 200초 | 600초 | 원본 ARM 갱신 12,000회 통과 |
| 표준 표시주기 59.8260983 Hz | 200.581357초 | 601.744072초 | 표시주기 tick으로 원본 ARM 갱신 12,000회 통과, 실기 측정 아님 |

두 스케줄 모두 게임 1분에는 25갱신이 필요합니다. 표준 표시주기의 하루 환산은 약 601.744초여서 명목 600초보다 약 0.291% 깁니다. 장시간 프레임 지연에서는 갱신당 정수 절삭량이 달라지므로 이 표만으로 지연 상황까지 확정할 수 없습니다.

ProjectZ 로프의 `NdsRopeRules.TicksPerSecond=60`, 총의 tick/60 및 자연휴식 elapsed*60와는 **명목 단위가 일관**됩니다. 다만 사냥시계 자체의 `HuntingSessionTimeline.Advance`는 연속 초를 1440/600으로 환산합니다. 즉 Unity의 시계가 실제 fixed tick 60회마다 원본 ARM을 그대로 실행하는 구현은 아닙니다. 표시는 게임 분 단위이지만 내부 경계/프레임 지연을 원본과 비트 단위로 같다고 승인하지 않습니다. 고정평가 S1의 실제시간 환산 근거는 보완되었으나 실기 전수 동등성은 별도 미검증으로 남깁니다.

## 후속 생산 구현 및 독립 재검증

위 조사 이후 `NdsHuntingClock.cs`에 원본의 64-bit timestamp, 첫 prime, 매 호출 정수 절삭, 400 carry, 연도/22시 경계를 구현했습니다. `HuntingSessionTimeline.Advance()`는 연속 비례 환산 대신 명시한 60 Hz 논리 틱으로 해당 생산 clock을 호출합니다. 첫 prime은 Start에서 경과시간 없이 호출하며, 25논리틱마다 게임 1분이 증가합니다. 렌더 프레임 지연은 논리 틱들로 분할합니다. 따라서 고정 scheduler에 대한 일치이며 물리 DS의 느린 프레임이나 지연까지 동일 재현한다는 의미는 아닙니다.

`verify_nds_clock.py`는 실제 ROM 명령으로 1,230개 경계 벡터와 12,000틱 전체 trace를 생성합니다. `validate_nds_clock.py`는 실제 생산 `NdsHuntingClock.cs`와 `HuntingSessionTimeline.cs`를 Unity에 설치된 C# 컴파일러로 별도 컴파일하여 이 벡터와 대조합니다. 원본 함수를 C#에 복제한 테스트 대역으로 비교하지 않습니다.

- raw helper: 첫 prime/zero timestamp/400 carry/32-bit low rollover/64-bit backwards branch/한 번에 긴 timestamp 증가/paused/stopped/22시/연도 경계.
- 실제 Timeline: 30·60·120·144 FPS의 매 render frame마다 원본 trace의 timestamp·분·carry·추가분과 비교.
- hitch 입력: 작은 frame들이 섞인 2.5초·17.083초·1000초 입력도 동일 논리틱 trace와 대조하고 종료 이후 초과시간 제외.
- 24틱에서 아직 0게임분, 25번째 틱에서 1게임분인 정확한 경계 확인.
- legacy fraction 저장은 전체 calendar 값을 되돌리지 않고 carry를 초기화하는 명시적인 호환 처리입니다. 원본 저장 포맷 재현이 아닙니다. 기존 calendar/season 회귀 366개 통과.

최신 결과는 `Document/Validation/NdsClock_Standalone_Validation.txt`에 생산 소스 SHA-256과 함께 저장합니다. Unity 전체 컴파일·실제 씬 재로드는 팀장이 별도 검증합니다. 이 문서만으로 전체 게임 점수나 실기 전수 일치를 승인하지 않습니다.
