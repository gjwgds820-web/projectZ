# ProjectZ 퇴근 전 작업 저장 — 2026-11-25

팀장 정리. 사용자의 퇴근 요청으로 추가 개발을 중지했습니다. 작업 루트는 `D:\project\projectZ`입니다. 커밋 없이 로컬 파일에 저장했습니다.

## 오늘 저장한 수정

| 분야 | 현재 저장 상태 |
| --- | --- |
| 원본 확보 | 바탕화면 `3150 Digimon Championship (KS).nds`를 읽었으며 기존 분석 해시와 일치했습니다. 새 전송이나 다운로드가 필요하지 않습니다. |
| 사냥 시간 | 원본 `min(출발 분 + 480, 1320)`에 따라 최대8시간, 최종22:00 종료. 준비 화면·남은 시간·종료 검증도 수정했습니다. |
| 로프 입력 | 지형 높이 보정이 반복 한도에 도달할 때 마지막 유효 좌표를 유지하도록 수정했습니다. |
| 원 판정 | 극점 순서/거리 판정,20슬롯,20틱 궤적 만료,96×96범위 조회를 연결했습니다. 알림 순서·중심 절삭 보완이 남았습니다. |
| 총12종 | 원본 명칭, 저항별 정지 시간, 즉시 명중, 산탄 중심+분산6회 처리. 특수 효과의 일부 세부 원본 동작은 미확인입니다. |
| 필드 장비22종 | 종류·와이어 길이/수명/배치 제한·저항별 피해를 반영했습니다. 먹이·폭탄·상태 효과의 추가 수정이 남았습니다. |
| 동물 휴식 | 일괄21:00~07:00 수면을 개체별 피로 누적과10~29초 자연 휴식으로 바꿨습니다. 실제 애니메이션 검증은 남았습니다. |
| 장비 반응 테이블 | Wildlife.xlsx에12개 반응 항목 추가. 힘과 분리했습니다. 현재15동물 값은 명시적인 ProjectZ 기본값1이며, 원본 디지몬과의 종 대응값이 아닙니다. |
| Excel→JSON | JSONConverter.exe 실행 성공. 기존 값 유지 검수 후 변환 JSON을 Unity 런타임 경로에 복사했습니다. |
| 계절별 출현 | 원본128개 출현표를 추출하고 순수 규칙·데이터 검증을 구현했습니다. 실제 스포너는 아직 육지7/바다3이며 연결 작업이 남았습니다. |

## 실제로 통과한 검증

- 최신 런타임 및 에디터 C# 컴파일: 모두 통과. Unity를 새로 실행하지 않고 설치된 Unity 컴파일러를 사용했습니다.
- 기존 ARM 출력과 로프 비교: 기본1800건, 실제 월드 거리 진입1800건, 피해율360건.
- 추가 상태 추적12000틱은 두 C# 진입 경로 비교이며 추가 ARM 검증 건수가 아닙니다.
- 수정된 사냥 시간34개 검사 통과.30/60/120/144FPS와8시간/22시 경계를 포함합니다.
- 최신 총기 순수 규칙139개 검사 통과.
- 출현 규칙8131개 assertion 통과.128표와2472개의 추가 생성 분기 입력을 포함하며, 실제 스폰된 몬스터 수를 검증한 결과는 아닙니다.
- 원본 원 판정은 제한된 ARM 명령 해석기로1004건 출력을 생성했습니다. 새 C# 판정과의 비교 실행은 아직 남았습니다.
- Excel 변환·기존 값 보존·런타임 JSON 바이트 일치 검수 통과.
- git diff --check 통과. 자동 줄바꿈 안내만 있었습니다.

**Unity 실제 플레이, 시각·입력·애니메이션까지 통과한 상태는 아닙니다.95점 또는100점을 부여하지 않았습니다.**

## 다음 작업 순서

1. 이 메모와 `Document/Validation/Hunting_Parity_Checkpoint_2026-11-25.json`을 읽습니다. 기록된 소스 해시와 최신 변경을 확인합니다.
2. 이미 열려 있는 ProjectZ Client Editor에 Pipeline으로 연결합니다. 라이선스 오류를 일으켰던 별도 Unity/batch 인스턴스를 다시 실행하지 않습니다.
3. 아래 알려진 통합 보완을 먼저 적용합니다. 새 기능을 늘리기 전에 현재 연결과 테스트를 마칩니다.
4. 원 판정·피로 독립 테스트를 저장/실행하고 Editor 검증 메뉴를 실제 Play Mode에서 실행합니다.
5. 계절·누적 시간·스폰 연결을 적용합니다. 원본 종과 ProjectZ15동물의 대응은 확인되지 않았으므로 원본 종별 확률과 동일하다고 표현하지 않습니다.
6. 고정 평가표에 따라 다시 평가합니다. 검증되지 않은 부분을 통과로 처리하거나 점수를 임의로 올리지 않습니다.

### 알려진 통합 보완

- 원 판정: 네이티브 중심을 정수 픽셀로 절삭해서 주변 반응 위치에 사용합니다. 기하학적 조회 성공과 Bind 성공을 분리하고 후보별 반응을 Bind 전에 실행합니다. HP0 대상도 기하학적 조회에는 포함합니다. 첫 터치 프레임의 샘플 생성 순서는 추가 확인이 필요합니다.
- 피로: `NdsWildlifeFatigue` 독립 테스트와 기존 `WildlifeSleepValidation`의21~07검사를 새 자연 휴식 검사로 교체해야 합니다. 테스트 프리팹은 Agent를 먼저 추가한 다음 Target을 추가해야 RequireComponent 중복이 없습니다.
- `ApplyNativeGunSleep/Stun`: 총 이외 폭탄에서도 사용할 수 있게 성공 여부 반환과 정지 상태가 없을 때 즉시 후속 처리 보완이 필요합니다. 총의 현재 호출은 반환값을 사용하지 않으므로 현재 컴파일은 통과합니다.
- 음식 유인: 반응 클래스0/1=90%,2=50%,3=0%로 보완. 음식 범위는 `WorldDistance(128)`/큰고기256으로 바꿔야 합니다. 지금 저장된 코드는 기존6/12 범위를 사용합니다.
- 마비 고기:2초 지연 뒤20~29초 마비. 현재 저장본에는 아직 기존 즉시 효과가 남습니다.
- 플래시: family11의0/1에70% 확률,2/3은0%; 지속10~29초. 폭탄의 잠/마비도 새 피로/후속 상태 API 연결이 남았습니다.
- 총: 무기 전환 시 재발사 제한, 산탄 세 번째 payload 바이트, 원본 그래픽 슬롯 부족과 실제3D 충돌을 추가 검증해야 합니다.
- 피로/독에 따른 이동 감속: `0x02111564..0x021115A4` 명령을 더 확인해야 합니다.
- 스폰 어댑터: 원본 프로필0의 기본 수12/10/8/6, 같은 종 추가 분기를 사용할 수 있습니다. 새 종을 다시 추첨하면 안 됩니다. 추가 생성 시 생성 수와 목표 수 모두 증가합니다. 원본 제외 종0x13을 임의의 ProjectZ 동물에 대응시키지 않습니다.
- 달력은 사냥을 다시 들어갈 때 유지되는 누적 게임 분/8일 계절이 필요합니다. 아직 실제 세션·스포너에 연결되지 않았습니다.
- 문서의 하루600초는 원본 도움말 기준입니다. 원본 clock interval400의 하드웨어 시간 환산은 더 확인해야 하며,576초라고 단정하여 바꾸지 않았습니다.

## 증거 파일과 재실행 도구

- `Document/Research/Hunting_Nds_Evidence_Audit_2026-11-25.md`: 고정100점 평가표. 예전의 ROM 미확보 설명은 본 메모로 갱신됩니다.
- `Document/Research/NdsHunting_EncounterTables.json`:128개 원본 출현표.
- `Document/Research/HuntingRope_EnclosureOracle.json`:1004개 제한된 ARM 해석 결과.
- `Document/Tools/nds_static.py`: 외부 패키지 없는 ROM/LLVM 읽기 도구.
- `Document/Tools/verify_nds_rope_trail_lifetime.py`:20틱 궤적 수명 증거. 저장은 됐지만 이번 마감에는 실행하지 않았습니다.
- `Document/Tools/native_enclosure_oracle.py`: 원본 판정 명령 해석 도구.
- `Document/Tools/compile_projectz.py`: Editor 추가 실행 없는 최신 C# 컴파일.
- `Document/Tools/Validate_NdsRope_Standalone.ps1`: 로프/시간 독립 검증.
- `Document/Tools/validate_hunting_managed.py --suite guns`: 최신 총기139개 검증.
- `Document/Tools/validate_nds_encounters.py`: 출현 규칙/표8131개 검증.
- `Document/Validation/Wildlife_Response_Converter.txt`, `Wildlife_Response_Data_Validation.json`: 변환 및 적용 검수.

## 환경 메모

현재 PC의 원본 ROM SHA256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

Windows 실행 도구가 간헐적으로 `orchestrator_helper_incomplete`로 실행 전에 실패했습니다. PC 호출을 순차 처리한 마지막 컴파일/검증/저장은 성공했습니다. 임의 권한 상승이나 반복 설치로 우회하지 않습니다. 앞서 대화형 Python/pip 실행의 별도 Visual Studio 원격측정 연결이 자동 승인 검토에서 거절된 경로는 다시 시도하지 않습니다.

사용자가 Unity를 직접 열어두겠다고 답했습니다. Editor.log에서 실제 프로젝트 임포트를 확인했으나 마지막 CLI 확인 시점에는 Pipeline 인스턴스가 발견되지 않았습니다. 다음에는 기존 Editor 연결부터 확인합니다.

다음 요청 예시: **“Document/Guides/Hunting_Resume_2026-11-25.md 읽고 이어서 진행해 주세요.”**

## Latest pause: merge repair saved; commit and push pending

This addendum supersedes earlier no-commit and Git-status notes. The user authorized fixing broken files, committing and pushing, then asked to leave the remainder until tomorrow.

- All 10 merge conflicts are resolved in working files. The Git index still lists them as unmerged because staging failed: `.git/index.lock` permission denied.
- Runtime and Editor managed compilation passed. Re-run checks passed: guns 139; real archive files 16; rope ARM comparisons 1800 + world-entry 1800 + damage-rate 360; timeline 34. Additional 12000 ticks compare C# paths, not extra ARM observations.
- Retained the verified native rules and integrated incoming HUD/session, input, availability and lifecycle fixes. Cross-reviews found no further merge regression.
- No assistant repair commit or push has completed. Remote access also failed Windows Git credentials; the connected GitHub repository lookup returned 404.
- Actual Unity Play Mode remains unverified. No ProjectZ Pipeline instance responded. Do not launch another Editor or batch instance.
- Source hashes and the latest compile manifest are recorded in `Document/Validation/Hunting_Parity_Checkpoint_2026-11-25.json`.
- On resumption, first complete and verify the saved merge commit/push through authorized Git access. Keep all existing user changes. Do not force push or reset the merge.
- NDS parity is still incomplete; no 95/100 or 100/100 score has been assigned.

## Resumed 2026-11-26: Git permissions still blocked

All 18 checkpoint hashes match. Changed text files have no conflict markers, metadata GUIDs are unique, converter/runtime JSON bytes match, and git diff --check passes. No source edits or repeated test runs were needed.

Official escalated git add was rejected before execution because sandbox approval is disabled. No merge commit or push was made. Do not bypass access controls. Document/Tools/Complete_Hunting_Merge.ps1 is prepared for the user to run from a normal authorized Windows PowerShell terminal. It checks reviewed hashes, merge parents, and remote state before staging explicit files, committing and pushing without force; it verifies remote SHA afterward. It has not been executed by the assistant.

ProjectZ Pipeline still reports no Editor instance. Actual Play Mode remains unverified.

## 2026-11-26 후속 작업

이 메모 이후 변경은 `Hunting_Resume_2026-11-26.md`와 `../Validation/Hunting_Parity_Checkpoint_2026-11-26.json`을 확인하세요. 이전 병합은 8ec2530으로 완료됐으며 이번 후속 개발과 검증 결과는 새 문서에 기록했습니다.
