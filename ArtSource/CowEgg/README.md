# 소 알 1차 제작 — CowEgg

참고 이미지처럼 삼각형 면의 각도와 명암이 보이는 로우폴리 모델입니다.
실제 메시를 삼각형으로 만들고 모든 면에 Flat Shading을 적용했습니다.
격자선, 와이어프레임, 삼각형 선을 그리는 텍스처는 사용하지 않았습니다.

아이보리 껍질과 불규칙한 검은 얼룩, 작은 뿔과 귀, 분홍색 코로 소의 특징을 표현했습니다. 눈·발·다리는 없는 수집형 알입니다.

## 파일

- CowEgg.blend: 수정용 Blender 원본. 모델과 확인용 Studio 조명·카메라 포함.
- CowEgg.glb: 모델만 포함한 glTF 2.0 파일. 4개 PBR 재질 내장.
- CowEgg.obj + CowEgg.mtl: 함께 사용해야 하는 정적 모델/재질 파일.
- CowEgg_Preview.png / CowEgg_Side.png: 실제 Blender 앞쪽 사선/측면 렌더.
- CreateCowEgg.py: 모델 재생성 코드.
- validation.json: 메시 및 내보내기 검수 결과.

## 모델 구성

메시 7개: Cow_Egg_Shell, 좌우 뿔, 좌우 귀, 좌우 콧구멍.
- 총 삼각형: 758개.
- 껍질 높이: 1.55m. 뿔을 포함한 전체 높이는 1.64m입니다.
- 밑바닥 중앙이 원점입니다. 게임에서는 루트를 균일하게 축소하세요.
- Blender: Z 위 / -Y 정면. GLB·OBJ: Y 위 / +Z 정면.
- 외부 텍스처 불필요. UV와 면별 노멀을 포함합니다.
- 정적 모델이며 애니메이션·충돌체·부화용 분할은 포함하지 않았습니다.

## 색상과 무늬 수정

| 재질 | 용도 | sRGB 색상 |
| --- | --- | --- |
| Cow_Shell_Ivory | 껍질 | #F2EEDC |
| Cow_Spots_Charcoal | 얼룩·귀·콧구멍 | #303743 |
| Cow_Nose_Rose | 코·귀 안쪽 | #E9989C |
| Cow_Horns_Cream | 뿔 | #DABF83 |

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

CreateCowEgg.py는 현재 Blender 씬을 초기화하고 같은 폴더의 .blend/.glb를 다시 저장합니다.
별도 폴더에서 실행하세요.

```text
blender --background --factory-startup --python CreateCowEgg.py
```

## 검수

Blender에서 전체 면이 삼각형이고 Smooth Shading 면과 Wireframe Modifier가 0개임을 확인했습니다.
각 메시의 비다양체 모서리는 0개입니다.
내보낸 파일의 좌표·노멀·UV·인덱스 및 퇴화 삼각형을 확인했습니다.
내보낸 모든 삼각형에서도 평면 노멀이 유지됩니다.
앞쪽 사선과 측면 렌더를 확인했습니다.

온라인 편집 프로젝트:
https://higgsfield.ai/3d-jutsu/896cd3be-e40c-4cef-9bb3-b27c8f0c6206
