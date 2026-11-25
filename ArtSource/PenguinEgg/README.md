# 펭귄 알 2차 수정 — PenguinEgg

참고 이미지처럼 삼각형 면의 각도와 명암이 보이는 로우폴리 모델입니다.
실제 메시를 삼각형으로 만들고 모든 면에 Flat Shading을 적용했습니다.
격자선, 와이어프레임, 삼각형 선을 그리는 텍스처는 사용하지 않았습니다.

기존 색상과 부리·날개 형태를 유지했습니다. 흰 배는 별도 돌출 메시에서 껍질의 재질 영역으로 바꾸어 표면이 끊기지 않게 했습니다. 기존 5,934개에서 최종 534개 삼각형으로 줄였습니다.

## 파일

- PenguinEgg.blend: 수정용 Blender 원본. 모델과 확인용 Studio 조명·카메라 포함.
- PenguinEgg.glb: 모델만 포함한 glTF 2.0 파일. 4개 PBR 재질 내장.
- PenguinEgg.obj + PenguinEgg.mtl: 함께 사용해야 하는 정적 모델/재질 파일.
- PenguinEgg_Preview.png / PenguinEgg_Side.png: 실제 Blender 앞쪽 사선/측면 렌더.
- CreatePenguinEgg.py: 모델 재생성 코드.
- validation.json: 메시 및 내보내기 검수 결과.

## 모델 구성

메시 4개: Egg_Shell, Egg_Wing_Left, Egg_Wing_Right, Egg_Beak_Emblem.
- 총 삼각형: 534개.
- 껍질 높이: 1.55m. 전체 높이도 1.55m입니다.
- 밑바닥 중앙이 원점입니다. 게임에서는 루트를 균일하게 축소하세요.
- Blender: Z 위 / -Y 정면. GLB·OBJ: Y 위 / +Z 정면.
- 외부 텍스처 불필요. UV와 면별 노멀을 포함합니다.
- 정적 모델이며 애니메이션·충돌체·부화용 분할은 포함하지 않았습니다.

## 색상과 무늬 수정

| 재질 | 용도 | sRGB 색상 |
| --- | --- | --- |
| Egg_Shell_DeepTeal | 껍질 | #23434E |
| Egg_Belly_Ivory | 흰 배 무늬 | #EFF4E9 |
| Egg_Wings_Teal | 날개 | #305863 |
| Egg_Beak_Amber | 부리 | #F5A847 |

Blender의 Material Properties > Base Color에서 색상을 바꾸세요.
몸체 무늬는 껍질 안의 재질 영역입니다. Edit Mode에서 원하는 재질을 고르고 Select를 눌러 해당 면을 선택할 수 있습니다.
조형 수정은 각 오브젝트를 선택해 Edit Mode에서 진행하세요.
면의 각진 느낌을 유지하려면 Shade Flat을 사용하세요.

## Unity에서 사용

1. OBJ와 MTL을 같은 Assets 하위 폴더에 넣습니다.
2. Model Import Settings의 Normals는 Import로 설정하여 면별 노멀을 유지합니다.
3. URP 재질이 필요하면 Universal Render Pipeline/Lit으로 지정하고 위 표의 Base Map 색상을 사용합니다.
4. 모든 재질의 Metallic은 0, Smoothness는 0.25가 기준입니다.
5. 루트 크기를 조정하고 씬에 배치하세요. 껍질 높이는 Scale 0.3 기준 약 0.465m입니다.

GLB를 사용하려면 프로젝트에 맞는 glTF 임포터가 필요할 수 있습니다.
Unity 에디터의 실제 임포트 테스트나 게임 씬 배치는 이번 작업에 포함하지 않았습니다.

## 코드 재생성

CreatePenguinEgg.py는 현재 Blender 씬을 초기화하고 같은 폴더의 .blend/.glb를 다시 저장합니다.
별도 폴더에서 실행하세요.

```text
blender --background --factory-startup --python CreatePenguinEgg.py
```

## 검수

Blender에서 전체 면이 삼각형이고 Smooth Shading 면과 Wireframe Modifier가 0개임을 확인했습니다.
각 메시의 비다양체 모서리는 0개입니다.
내보낸 파일의 좌표·노멀·UV·인덱스 및 퇴화 삼각형을 확인했습니다.
내보낸 모든 삼각형에서도 평면 노멀이 유지됩니다.
앞쪽 사선과 측면 렌더를 확인했습니다.

온라인 편집 프로젝트:
https://higgsfield.ai/3d-jutsu/a1a21a9c-a9a9-4508-918f-0a8495168ee2
