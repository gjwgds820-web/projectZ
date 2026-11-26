# 사냥 개체 관리자 추가 조사 — 2026-11-26

기획자 독립 QA 조사입니다. **일반 사냥의 개체 관리자 갱신 루프에는 빈 슬롯을 자동 보충하는 분기가 없습니다. 다만 전체 사냥 중 보충이 없다는 증명은 아직 아니므로 N7은 UNVERIFIED로 유지합니다.** 생산 C#과 Unity는 수정하거나 실행하지 않았습니다.

사용한 원본 ROM SHA256은 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`입니다. 원본 바이너리를 저장소에 복제하지 않았습니다.

## 새로 좁힌 실제 호출 경로

| 단계 | 원본 주소 | 확인 내용 |
|---|---|---|
| 사냥 초기화 | `0x0211F168..16C` | manager 설정 함수에 mode2를 전달합니다. |
| manager 설정 | `0x02064EC8` | mode를 manager+0x10C에 저장합니다. |
| 목록 생성 | `0x02065254..258` | manager mode를 읽어 기존 개체 생성자의 mode 인자로 넘깁니다. |
| 개체 mode 저장 | `0x02063CB8` | object+0x6F4에 mode를 저장합니다. |
| mode2 parent 생성 | `0x02064028..4050` | `0x0210EBF8` 생성자를 호출하고 parent를 object+0x704에 저장한 뒤 초기화합니다. |
| parent vtable | `0x0210EC54` / `0x0212CE60` | 생성자가 지정하는 vtable의 update 슬롯+0xC는 `0x0210EDFC`입니다. |
| 사냥 frame | `0x02120C70` | `0x02064FC8` manager 갱신을 호출합니다. |
| 기존 슬롯 순회 | `0x02064FC8..500C` | manager+0xC의 32개 슬롯을 순서대로 읽습니다. null 슬롯은 건너뛰고, 기존 object 첫 word가0일 때만 `0x02064100`을 호출합니다. |
| 개체 update 분기 | `0x020641F0..641FC` | mode2는 object+0x704의 vtable+0xC를 호출하므로 위 parent update로 연결됩니다. |
| parent 내부 child | `0x0212CF38` | 별도 child vtable의 update 슬롯은 `0x0211097C`입니다. 이 child의 전체 생성/호출 경로를 이번 oracle에서 실행하지는 않았습니다. |

이전에는 `0x02064100`의 +0x700/+0x704 간접 호출이 어떤 종류의 객체를 갱신하는지 열려 있었습니다. 이번에는 일반 사냥의 mode2 선택과 +0x704 parent 생성자를 정적 명령·테이블 검증으로 연결했습니다. mode1의 +0x700 경로를 일반 사냥이라고 간주하지 않습니다.

## 새 bounded 원본 실행

`Document/Tools/verify_nds_spawn_manager_frame.py`는 실제 `0x02064FC8` ARM과 `0x020659F8` counter reset을 실행합니다.

- 32개 위치 각각의 null/기존 객체, 첫 word0/1/0xFFFFFFFF, 전체 및 혼합 배열을 사용했습니다.
- frame 인자0/1을 포함해 **198개 레이아웃, 594회 manager frame**을 완료했습니다.
- 매 실행에서 정확한 기존 객체만 순서대로 update delegate에 전달됐습니다.
- registry 포인터 배열은 변하지 않았고 manager+0x120만 원본 reset 경로에서0이 됐습니다.
- manager 본체의 직접 호출은 counter reset과 기존 객체 update 두 개뿐입니다. 알 수 없는 다른 호출이 발생하면 oracle이 실패합니다.

실행 명령:

```powershell
& 'C:\Users\PC1\.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe' -I -S 'Document/Tools/verify_nds_spawn_manager_frame.py' 'C:/Users/PC1/Desktop/3150 Digimon Championship (KS).nds'
```

결과는 `Document/Validation/Nds_Spawn_Manager_Frame_2026-11-26.json`입니다.

## 이 검사로 확정하지 못한 부분

`0x02064100`의 기존 개체 update 본문은 기록용 delegate로 대체했습니다. 따라서 **594회 실행은 실제 사냥594프레임이나 포획 후 장시간 관측을 뜻하지 않습니다.** 빈 슬롯 레이아웃도 입력 fixture이며 실제 포획 함수를 실행해 만들어진 것이 아닙니다.

전체 parent/child FSM 또는 다른 사냥 frame callback이 기존 객체의 종/활성 상태를 바꾸는지, 등록·삭제·재활성화 writer가 다른 alias를 통해 호출되는지는 아직 닫히지 않았습니다. 기존 즉시 포획 경로와 진입 초기화의 직접 호출 조사도 이 공백을 대신하지 못합니다.

다음 조사는 mode2 parent `0x0210EDFC`의 모든 state callback과 object registry writer를 연결하고, 종 데이터 변경/숨김 복귀/포획 완료를 구별해야 합니다. 별도로 시간대 전환·맵 이탈·포획 후 긴 실행의 원본 추적이 필요합니다. 확인 전에는 임의의 보충 타이머를 추가하거나 N7에 점수를 부여하지 않습니다.
