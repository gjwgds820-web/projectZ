# 기획자 4차 사전 독립 검토 — 2026-11-26

새 점수를 부여하지 않습니다. 마지막 확정 기록은 반복3의78/100점이며, 고정57조건·총100점·정의SHA256 `1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287`을 그대로 유지합니다. 아래는 새 구현을 실제 Unity에서 검증하기 전에 남은 입증 범위를 정리한 것입니다.

## 새 근거의 의미와 범위

| 제출 근거 | 입증한 범위 | 아직 대체하지 못하는 검증 |
| --- | --- | --- |
| Bomb 원본26,100frame / 생산helper366,434assert | 공용counter·10slot·53/58/55·fade·particle 수명 | 실제 FieldGear 호출, actor dispatch, 실제 설치/재고/슬롯 반환 |
| SupportLure 원본114,915frame / 생산helper783,407assert | light4860수명·pulse, decoy preview/commit/이동/충돌후141update종료 | actor의 지속유인·최근접/목표 상태, 실제 입력·map·mine callback |
| Food clock28,375assert 및 원본portion/frame latch | 종별animation14/24·첫frame1 latch·단계소비·최종portion | actor transition과 renderer 호출 순서, 실제 최초 game-update bite |
| Brace 원본3670frame 및 새 runtime fixture | nativeSeed만으로 brace 발생·counter·실제wear+1/강제이동억제/3px재개를 검사하도록 설계 | 새 MVID 실제 Unity 실행 결과 |
| CommonOrdering 새 runtime fixture | 독만료/활성화 둘째tick과 회복 첫tick을30/60/120/144FPS로 검사하도록 설계 | 숨김복귀 첫tick 이후 같은 renderframe의 남은 native tick 처리 |

실행 건수는 해당 helper의 검증량이며 전체게임 동작의 합격 점수로 환산하지 않습니다. 새 runtime fixture는 실제 실행 전 PASS가 아닙니다.

## 남은 고정조건별 검사 요구

### R3 / R7 / R10 / U3

- R3/R10/U3: 기존 로프 audit의 잘못된 stroke 시작점만 교정합니다. 같은 폐곡선·후보·판정은 유지하고, 다시 그린 직후 양쪽 marker 유지 assertion을 추가합니다. 이어서159.5→160.4 반native tick 투영변화, 이동 전 거리파단, HP0 소수frame당김/소모/파단,4FPS이동량,내구0/거리파단HUD까지 실행해야 합니다.
- R7: `HuntingNativeBraceValidation`은 강제braceTicks 주입 없이 nativeSeed를 쓰며 실제 loop→retouch→70tick wear/stop/resume와 flee절반을 검사하므로 방향이 적합합니다. 원본trace와 실제 runtime 결과가 모두 있어야 닫습니다.

### H1 / M4

독 만료·활성화와 회복을 native tick마다 원본 순서로 처리해야 합니다. 독counter599/duration600 또는pending2와 recoverycounter360을 겹치는 기존 새fixture 외에 반대 tick배치, HP0 준비 해제 경계도 확인합니다.

**담당이 아직 미완결이라고 확인한 경우:** 숨김 해제가30FPS프레임의 첫native tick에서 발생하면 원본은 둘째native tick부터 common update를 재개하지만, 현재 hidden분기 전체return은 둘째tick까지 생략합니다. '다음 렌더프레임'을 '다음 native tick'과 같다고 취급할 수 없습니다. 복귀프레임의 남은tick과 각carry를 처리하고 HP/독/포만도/피로 및 작은blocker 동일셀복귀 회귀를 검사해야 합니다.

### G4 / G5

- G4: 반복피격의120으로reset과 잔여90계산을 구별합니다. 수면→마비/반대의 후속대체, 거부상태의기존후속/RNG보존, normal·naturalrest·fieldstun·magnet/spark·ropebound(그립유/무)·HP0·trapapproaching/ready·hidden·collected를 원본 동일dispatch별로 묶어 검사합니다.
- **새 원본확인:** state9 timer0은event46조회보다 먼저후속상태로 전이하여 해당event46을 무시합니다. 담당은 Unity InputSystem의즉시Gun처리와Agent.Tick 사이 동일tick순서를 아직 원본처럼 보장하지 못한다고 명시했습니다. 만료직전/직후 테스트만으로 이정확한동일tick경계를 대체할 수 없습니다.
- G5의scatterpayload byte2·10시각slot포화/반환은 별도로 남습니다. 실제겹침표본 중복event억제PASS만으로전체PASS가되지않습니다.

### F2

- 음식: 최종portion에서fatigue비증가·fullness clamp없음, species93/131의다른주기, marked191의frame1없음, 소비중IsBound변경, 중단/재접근·비활성음식,같은frame의여러소비자를검사합니다.
- 원본연구는애니메이션업데이트 기준25/31 및56/62를확인했지만 actor transition↔renderer실호출순서와첫wall-clockbite를미확인으로명시합니다. 이경로가확인되기전에는helper주기만으로전체F2를닫지않습니다.
- Light: 최초확률추첨이거리검사보다먼저, 이미붙은경우재추첨없음,반경<128진입/>128이탈,독립lightflag,도착→state19의180..600update휴식→저장source주변재목표,빛소멸/범위이탈시해제를확인합니다.
- Decoy: 독립decoyflag,최초추첨/재부착,현재움직이는좌표매이동update추적,decoy가state2를벗어나면flag해제와현재자리목표를검사합니다. 공통IsFieldLured가서로의확률이나소유권을우회하면안됩니다.

### F3 / F4

- 실제FieldGear.Tick에서공유bombcounter·다중슬롯ascending순서·같은code최초우선/높은code우선·범위판정전event선택·53피해와58상태분리·55무피해·피해이후slot점유·정확한반환을30/60/120/144FPS에서검사합니다.
- 같은native tick의mine53/bomb53·58·55/decoy54/light56가따로즉시효과를적용하지않는지확인합니다. Gear담당은공통fieldpendingqueue로통합수정중이라고답했습니다. Gun46은외부즉시입력으로남아있으므로원본전체framequeue와동일하다고주장하면안됩니다.
- Light는daytime설치허용,단일controller재배치무시,입장mapVariantSnapshot고정과현재시계변화독립,4860update수명과비활성pulse중수명감소를검사합니다.
- Decoy는두번째new-touch-down과held/release를구별하고181update자동timeout우선,commit시재고정확히1회,zeroaim,움직임0.5nativepixel/Q12,viewport원점,지뢰우선/맵충돌,충돌포함141update종료,preview/이동/정리중재배치무시를검사합니다.
- **추가발견: mine pool반환미확정.** 기존`Nds_Trap_Wire_Followup`은state7이후particle/slot반환이전사되지않았다고명시합니다. 현재FieldGear는2번째update피해와동시에`RemoveAt`,fixture도`PlacedCount==0`을기대합니다. 새BombController는별도bombFSM이므로이기대를입증하지않습니다. 지뢰10slot가득찬상태에서한지뢰폭발후몇tick부터재설치가능한지원본FSM/particle완료를추적하고fixture를고쳐야합니다. trap/wire담당이추가조사를수락했습니다.
- 기존원본문서가남긴wire2D몸통baseline교차/마그넷반폭접촉과ProjectZ반경접촉의대응도명확히유지해야합니다. 이미합의된3D회피표현은별도이나,감지규칙이동일하다고주장할경우그수치/경계근거가필요합니다.

### N7

장시간/시간경과·이탈·포획후보충 여부는직접생성호출이초기화에만있다는근거만으로완결되지않습니다. 간접호출·기존slot재활성화/종변경의배제또는원본실행추적이남습니다.

## 다음 평가 절차

4차 source freeze → 현재runtime/editorMVID의전체Unity검사 → 원본/실제결과보존 → 같은57조건재채점 순서를유지합니다. 통과하는부분과미확인부분이한조건에함께있으면전체조건점수를선지급하지않습니다. 95점이상이라도치명적미해결오류가남으면팀장최종검토를요청하지않습니다.
