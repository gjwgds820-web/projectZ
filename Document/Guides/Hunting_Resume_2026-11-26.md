# ProjectZ 사냥·포획 재개 메모 — 2026-11-26

현재 1차 결과는 **기획자97/100, 팀장 직접 검토 통과**입니다. 14차 통합32/32, 실제 재로드20개, 수용량 선택11개, 60초 실제 플레이를 같은 최신 Runtime에서 통과했습니다. 57조건 중55PASS/2미검증이며 게임 전체 완성도 점수가 아닙니다.

## 먼저 읽을 파일

- `Document/Validation/Hunting_TeamLead_Review_2026-11-26.md`
- `Document/Validation/Hunting_Planner_Iteration_14_2026-11-26.md`
- `Document/Validation/Hunting_QA_Loop_State_2026-11-26.json`

## 남은 원본 검증

- G5 2점: 산탄 payload 일부와10개 시각 효과 슬롯의 수명·반환 처리.
- N7 1점: 장시간·개체 이탈·포획 이후 보충 스폰의 모든 경로.

미확정 항목에 점수를 주거나 기준을 줄여100점으로 만들지 않습니다. 원본 R8 내구 보존 가정 및 E4 HP0 후보 제외 설명의 오류는 정정 근거가 있으므로 역사적 문구를 그대로 구현하지 않습니다.

## 현재 환경과 저장

`D:\project\projectZ`, Unity 프로젝트 `Client`. 기존 Unity Editor를 MCP로 이용했습니다. Play는 종료했고 씬은 깨끗합니다. 기존 사용자 저장·백업은 변경하지 않았습니다. 수정 파일은 저장됐으며 이번 반복을 커밋·푸시하지 않았습니다. 이전 Git 쓰기 제한을 우회하지 않습니다. Unity 추가 실행으로 과거 라이선스 오류를 반복하지 않습니다.

## 재검증 규칙

수정할 경우 파일 소유권을 나눈 뒤 모두 동결하고 새 회차 manifest를 만듭니다. 관리 컴파일→Unity 명시적 recompile→실제 DLL/PDB 소스 해시와 MVID 확인→Play/START HUNT→HuntingParityValidation.Run 순서입니다. 최종 Runtime이 바뀌면 actualReload/live도 다시 실행합니다. 기존 회차 manifest/ZIP/실행 기록을 덮어쓰지 않습니다. 기획자 독립 채점95 이상 후 팀장이 직접 검토해야1차 보고할 수 있습니다.
