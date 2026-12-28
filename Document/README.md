# ProjectZ 문서

기획서와 현재 개발 자료를 찾는 시작점입니다. 2026-11-17 정리.

| 폴더 | 내용 | 기존 파일 수 |
| --- | --- | ---: |
| [Planning](Planning/) | 기획서 원본과 양식 | 8 |
| [Guides](Guides/) | 현재 구현 설명·설정·테이블 사용법 | 13 |
| [Research](Research/) | NDS 분석·설계 근거·로프 검증 기준 데이터 | 5 |
| [Validation](Validation/) | 최근 검증 기록·로그 및 새 검사 결과 저장 위치 | 15 |
| [Media](Media/) | 물 표현 비교 4장·포획 설명 화면 2장 | 6 |
| [Tools](Tools/) | MCP 연결·확인 및 NDS·로프 검증 스크립트 | 8 |
| [Archive](Archive/) | Curved World 적용 전 씬 백업(설정 코드에서 사용) | 1 |

## 자주 보는 문서

- [사육장 한도와 공사 시간](Design/ZooOpening.md#설치와-강화) · [공사와 수송선 검증](Validation/ZooConstruction/README.md)
- [개발 콘솔과 시간 이동](Design/ZooConsole.md) · [길 편집과 직원 전용로](Design/ZooPaths.md)
- [동물원 운영과 비용 설정](Design/ZooOperations.md) · [직원과 부화소](Design/ZooStaff.md) · [동물 돌봄](Design/ZooBond.md) · [오프라인 운영](Design/ZooOffline.md)

- [Android 테스트 APK 빌드와 에셋 용량 확인](Guides/AndroidTestBuild.md)
- [Android 셰이더 경고 처리와 게임 화면 검증](Validation/AndroidShaders_2026-12-21/README.md)
- [첫 초원 구매부터 개장까지 · 상점, 직원, 방문객, 지도 변경과 검증](Validation/ZooProgression_2026-12-18/README.md)
- [지도 확장 9개 구역 · 해금 전후와 검증 결과](Validation/ZooExpansion_2026-12-18/README.md)
- [동물원 꾸미기와 방문객 개선 8종 · 미리보기 사용법과 Unity 화면](Validation/ZooPark_2026-12-18/README.md)
- [모바일 가로형 동물원 게임 11종 비교](Research/MobileZoo/README.md) · [화면 갤러리](Research/MobileZoo/index.html)
- [Unity 폴더 구조와 주요 씬](Guides/UnityAssets.md)
- [포획 구현](Guides/HuntingRope_Implementation.md)
- [동물 스탯과 포획 밸런스](Guides/HuntingCapture_Balance.md)
- [동물 끼임 수정](Guides/HuntingWildlife_Navigation_Fix.md)
- [숨기·도주 구역](Guides/HuntingRefuge_Implementation.md)
- [물 표현 2종](Guides/HuntingOcean_Implementation.md)
- [동물 Excel/JSON 테이블 사용법](Guides/Wildlife_Table_Guide.txt)
- [NDS 스폰 분석](Research/HuntingSpawn_Nds_Research.md)
- [최근 동물 이동 검증](Validation/HuntingWildlife_Navigation_Validation.txt)

## 정리 기준

- 기존 727개 중 56개를 보관하고, Git으로 복구할 수 있는 과거 기록·백업 671개(29.22 MiB)를 삭제했습니다. 이 README는 새로 추가했습니다.
- 삭제: 예전 에셋 복구용 백업 601개, 오래된 테스트 화면, 완료된 초기 지형·카메라 작업 결과, 임시 변환·빌드 로그.
- 보관: 기획서 8개, 구현 설명, NDS 분석, 최신 포획·도주 검증, 검증 실행 도구, 물 비교 화면.
- `Research/HuntingRope_NdsOracle.json`은 C# 로프 수식 검증이 읽는 기준 데이터입니다. 일반 로그와 달리 삭제하면 검증할 수 없습니다.
- `Archive/HuntingGround_BeforeCurvedWorld.unity.txt`는 Curved World 설정 코드가 참조하는 최초 씬 백업입니다.
- 검증 코드의 출력 위치도 Validation/Media로 맞췄습니다. 삭제한 결과 파일은 해당 검사를 다시 실행하면 생성됩니다.
- 기획서와 연구 문서는 작성 당시 내용입니다. 현재 적용 상태는 Guides의 구현 문서와 실제 코드를 함께 확인하세요.

## 삭제 파일 복구

삭제 대상은 모두 아래 커밋에 동일한 내용이 있는 파일만 선택했습니다(텍스트 줄바꿈 차이 제외). 이번 정리는 커밋하지 않았습니다.
`a2a2764fe416e83e6a5e5084b7b5bcb7c2948352`

프로젝트 루트에서 필요한 원래 경로를 지정해 복구할 수 있습니다. 예전 에셋 백업 복구 예시:

```powershell
git restore --source=a2a2764fe416e83e6a5e5084b7b5bcb7c2948352 -- "Document/AssetRenderingBackup"
```

## 보관 파일 목록

### Planning

- [00_기획서 양식.pptx](<Planning/00_기획서 양식.pptx>)
- [01_게임전체기획서_v0.1.pptx](<Planning/01_게임전체기획서_v0.1.pptx>)
- [02_동물_몬스터기획서_v0.1.pptx](<Planning/02_동물_몬스터기획서_v0.1.pptx>)
- [03_동물원_시설기획서_v0.1.pptx](<Planning/03_동물원_시설기획서_v0.1.pptx>)
- [04_사육사_교대근무기획서_v0.1.pptx](<Planning/04_사육사_교대근무기획서_v0.1.pptx>)
- [05_탐험_포획기획서_v0.1.pptx](<Planning/05_탐험_포획기획서_v0.1.pptx>)
- [06_수송_보호소_분양기획서_v0.1.pptx](<Planning/06_수송_보호소_분양기획서_v0.1.pptx>)
- [07_경제_성장밸런스기획서_v0.1.pptx](<Planning/07_경제_성장밸런스기획서_v0.1.pptx>)

### Guides

- [AssetRendering_Report_KO.txt](<Guides/AssetRendering_Report_KO.txt>)
- [CurvedWorld_Guide.txt](<Guides/CurvedWorld_Guide.txt>)
- [HuntingCapture_Balance.md](<Guides/HuntingCapture_Balance.md>)
- [HuntingOcean_Implementation.md](<Guides/HuntingOcean_Implementation.md>)
- [HuntingRefuge_Implementation.md](<Guides/HuntingRefuge_Implementation.md>)
- [HuntingRope_Implementation.md](<Guides/HuntingRope_Implementation.md>)
- [HuntingSleep_Implementation.md](<Guides/HuntingSleep_Implementation.md>)
- [HuntingWildlife_Navigation_Fix.md](<Guides/HuntingWildlife_Navigation_Fix.md>)
- [ProjectZ_Decoration_Catalog.txt](<Guides/ProjectZ_Decoration_Catalog.txt>)
- [ProjectZ_Hunting_Setup_KO.txt](<Guides/ProjectZ_Hunting_Setup_KO.txt>)
- [ProjectZ_KayKit_Setup_KO.txt](<Guides/ProjectZ_KayKit_Setup_KO.txt>)
- [ProjectZ_Map_Setup_KO.txt](<Guides/ProjectZ_Map_Setup_KO.txt>)
- [Wildlife_Table_Guide.txt](<Guides/Wildlife_Table_Guide.txt>)

### Research

- [HuntingCapture_BalanceAudit.md](<Research/HuntingCapture_BalanceAudit.md>)
- [HuntingRope_Capture_ReverseDesign.md](<Research/HuntingRope_Capture_ReverseDesign.md>)
- [HuntingRope_NdsOracle.json](<Research/HuntingRope_NdsOracle.json>)
- [HuntingRope_OriginalResearch.md](<Research/HuntingRope_OriginalResearch.md>)
- [HuntingSpawn_Nds_Research.md](<Research/HuntingSpawn_Nds_Research.md>)

### Validation

- [CurvedWorld_Validation.json](<Validation/CurvedWorld_Validation.json>)
- [HuntingCapture_Balance_Validation.txt](<Validation/HuntingCapture_Balance_Validation.txt>)
- [HuntingRope_Freehand_Validation.txt](<Validation/HuntingRope_Freehand_Validation.txt>)
- [HuntingRope_Hold_Realtime_Validation.txt](<Validation/HuntingRope_Hold_Realtime_Validation.txt>)
- [HuntingRope_Hold_Validation.txt](<Validation/HuntingRope_Hold_Validation.txt>)
- [HuntingRope_IntegrationAudit_Validation.txt](<Validation/HuntingRope_IntegrationAudit_Validation.txt>)
- [HuntingRope_NdsArithmetic_Validation.txt](<Validation/HuntingRope_NdsArithmetic_Validation.txt>)
- [HuntingRope_NdsFlow_Validation.txt](<Validation/HuntingRope_NdsFlow_Validation.txt>)
- [HuntingRope_NdsNative_Validation.txt](<Validation/HuntingRope_NdsNative_Validation.txt>)
- [HuntingRope_NdsRealtime_Validation.txt](<Validation/HuntingRope_NdsRealtime_Validation.txt>)
- [HuntingRope_Validation.txt](<Validation/HuntingRope_Validation.txt>)
- [HuntingSpawn_Nds_Validation.txt](<Validation/HuntingSpawn_Nds_Validation.txt>)
- [HuntingWildlife_Navigation_Validation.txt](<Validation/HuntingWildlife_Navigation_Validation.txt>)
- [Wildlife_Console_Verified.log](<Validation/Wildlife_Console_Verified.log>)
- [Wildlife_Random_RuntimeCheck.json](<Validation/Wildlife_Random_RuntimeCheck.json>)

### Media

- [HuntingCapture_Alert.png](Media/HuntingCapture_Alert.png)
- [HuntingCapture_Balance_Preview.png](<Media/HuntingCapture_Balance_Preview.png>)
- [HuntingOcean_Continuous.png](<Media/HuntingOcean_Continuous.png>)
- [HuntingOcean_Continuous_Night.png](<Media/HuntingOcean_Continuous_Night.png>)
- [HuntingOcean_Hexagonal.png](<Media/HuntingOcean_Hexagonal.png>)
- [HuntingOcean_Hexagonal_Night.png](<Media/HuntingOcean_Hexagonal_Night.png>)

### Tools

- [Check_ProjectZ_Codex.cmd](<Tools/Check_ProjectZ_Codex.cmd>)
- [Connect_ProjectZ_Codex.cmd](<Tools/Connect_ProjectZ_Codex.cmd>)
- [inspect_nds_hunting_spawns.py](<Tools/inspect_nds_hunting_spawns.py>)
- [validate_rope_hold_realtime.cs](<Tools/validate_rope_hold_realtime.cs>)
- [validate_rope_realtime.cs](<Tools/validate_rope_realtime.cs>)
- [verify_nds_movement.py](<Tools/verify_nds_movement.py>)
- [verify_nds_rope.py](<Tools/verify_nds_rope.py>)
- [verify_nds_rope_flow.py](<Tools/verify_nds_rope_flow.py>)

### Archive

- [HuntingGround_BeforeCurvedWorld.unity.txt](<Archive/HuntingGround_BeforeCurvedWorld.unity.txt>)
