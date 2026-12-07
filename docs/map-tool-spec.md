# 맵 제작 툴 설계 (MCP 자연어 맵 생성)

이 문서는 현재 설계와 동작을 주제별로 정리한다. 날짜별 변경, 측정값과 검증 기록은 [changelog.md](changelog.md)에 둔다.

## 목표와 방향

Unity에서 지형을 만들고, 프리팹과 식생을 배치하고, 이동 가능 영역과 경로를 검증하는 맵 제작 툴이다. 완성된 맵은 Unity 씬으로 저장한다. 툴의 모든 기능을 MCP로 제공해 자연어 프롬프트만으로 맵을 만들고 고칠 수 있게 하는 것이 목표다.

- **지형**: 높이맵 기반 Unity Terrain을 쓴다. 높이맵으로 표현할 수 있는 지형이면 충분하다.
- **저장 단위**: 맵 하나를 씬 하나로 저장한다. Terrain, 프리팹 인스턴스, 식생, 길찾기 데이터를 함께 연다.
- **에셋**: 분류·분위기 태그와 배치 속성을 가진다. AI는 프롬프트에 맞는 후보를 고르고, 툴은 지형과 배치 조건을 검사한다.
- **길찾기**: XZ 평면 그리드, 이동체 프로필별 막힘, A*로 계산한다.
- **에디터와 MCP**: 사람이 에디터에서 하는 작업과 MCP 명령이 같은 저작 코드를 호출한다.
- **재사용**: 맵과 개별 리소스를 다른 Unity 게임에서 쓸 수 있게 패키지로 내보낸다. 실행에 필요한 런타임 코드와 셰이더도 함께 배포한다.

## 씬 구성과 저장

| 구성 | 저장 방식 |
| --- | --- |
| 맵 루트(`MapTerrainRoot`) | 맵 ID, 생성 시드, 영역별 규칙과 수동 편집 정보 |
| Terrain | 맵 폴더의 전용 `TerrainData`(높이맵, 표면 레이어, 터레인 나무)와 지형 머티리얼 |
| 오브젝트 | 건물, 바위 등은 원본과 연결된 Prefab Instance(`MapPrefabPlacement`)로 저장한다. 위치·회전·스케일과 맵별 예외는 인스턴스에 남긴다. |
| 식생 | 레이어 인스턴스(`MapFoliageLayer`), 프리팹 오브젝트(`Foliage Trees` 루트 아래), 터레인 나무. 자세한 내용은 [식생](#식생) 참고. |
| 길 | 스플라인과 설정만 저장하고 메시는 로드할 때 다시 만든다(`MapRoad`). |
| 길찾기 | 설정과 수동 차단은 `MapNavigation`에 두고, 구운 그리드는 맵 폴더의 `<맵> Navigation.asset`에 둔다. |

지형, 배치 규칙, 수동 편집이 저장 원본이다. 식생 결과와 이동 그리드는 이 원본에서 다시 계산할 수 있다.

## 리소스 카탈로그

**Map Tool → Map Resource Manager**에서 `Assets/Map Resources/Map Resource Catalog.asset`을 편집한다.

- **등록**
  - 프리팹과 Terrain Layer를 GUID 기반 ID로 관리한다.
  - 분류는 나무(Tree), 풀·관목(Grass), 프롭(Prop), 건물(Building), 지형 표면(Surface)이다. 테마·기후·태그는 여러 개 줄 수 있다.
  - 폴더 스캔으로 후보를 보여 주고, 검토 후 등록한다. Project에서 선택하거나 드래그해서 등록할 수도 있다.
- **찾기와 편집**
  - 분류·테마·기후·태그를 조합하고 검색으로 좁힌다.
  - 여러 개를 고르면 일괄 편집한다. 일괄 편집에서 빈 입력은 기존 값을 유지한다.
  - 지형 표면은 컬러·노멀·마스크 텍스처와 타일 설정을 편집한다.
- **테마**
  - 저장하는 것: 선호·제외 태그, 기후 조건, 표면 채널(최대 4개), 진흙 표면.
  - 새 맵에 적용하면 첫 채널을 칠하고, 식생 리소스의 선호 표면과 밀도·간격·경사·스케일로 식생 지역을 만든다. Tree 종류는 프리팹 오브젝트 지역(PrefabObjects), 나머지는 레이어 지역(Instanced)이다.
  - 실제 페인팅과 생성은 후속 명령으로 한다.
- **명령**: `map_create`의 `theme` 인수는 테마 ID다. 배치·식생·네비게이션 명령은 프리팹 경로 대신 카탈로그 ID를 받을 수 있다.

## 지형

- **새 맵**
  - **Map Workspace**에서 만든다. `Assets/Maps/<맵 이름>`에 씬, TerrainData, 지형 머티리얼을 저장한다.
  - 크기는 128 × 128 m, 높이 범위는 48 m, 높이맵 기본 해상도는 257²다.
  - 시작 Terrain Layer(Grass, Dry Soil, Mud, Gravel)와 머티리얼 원본은 `Assets/Map Resources/Default Surfaces`에 있다. 없으면 만든다(`MapDefaultAssets`).
- **높이**
  - 시드·기복·평탄화 사각형으로 생성한다(`map_generate_heights`).
  - RAW16을 가져올 수 있다(`map_import_raw16`). 바이트 순서, Z행 뒤집기, 검정·흰색의 높이를 지정한다.
  - 높이가 바뀌면 길을 다시 만든다.
- **세부 편집**: 조각과 브러시 페인팅은 **Select terrain for painting**으로 Terrain Inspector를 열어 한다. **Save map**은 씬과 지형 에셋을 함께 저장한다.
- **조회**: 높이·경사·표면 조회는 Unity Terrain을 기준으로 한다.

## 지면 표현

지형 셰이더(`MapTerrain.shader`)는 URP Terrain Lit의 정점 셰이더와 스플랫 혼합을 재사용하고, 프래그먼트는 직접 작성했다(`MapTerrainPasses.hlsl`, `MapTerrainSurface.hlsl`).

- **POM**: 레이어 UV를 샘플링하기 전에 마스크 B(높이)로 시차 차폐 매핑을 한다. DepthNormals 패스에도 같은 노멀과 smoothness를 쓴다.
- **지면 설정**: 지형의 `MapGroundSurface`가 진흙 레이어, 젖음, 웅덩이 수위, 어둡게 하기, 반사 과장, 시차 깊이, 빗물 잔물결, 진흙 틴트, 젖은 막(clear coat)을 MaterialPropertyBlock으로 넣는다.
  - 프리셋: `dry_soil`, `damp`(새 맵 기본), `black_mud`, `flooded`
  - 적용: `map_set_ground`, Workspace의 Ground 패널
  - 웅덩이는 진흙 레이어 높이가 수위보다 낮은 곳에 생긴다.
- **반복 완화**: hex-tiling(`MapTerrainTiling.hlsl`)을 쓴다.
  - 육각 셀마다 텍스처를 밀고 돌린 사본 세 개를 높이 대비로 섞는다.
  - 카탈로그 태그 `directional` 레이어(바퀴자국 등)는 회전하지 않는다.
  - 수십 m 규모의 매크로 노이즈가 밝기·채도·광택·젖음·웅덩이를 흔든다.
  - `map_set_ground` 인수: `anti_tiling`, `tiling_contrast`, `tiling_cells`, `macro_variation`, `macro_scale`, `directional_layers`.
- **레이어 경계**
  - `map_paint_surface`는 사각형·타원을 칠한다. 기본으로 경계 감쇠(`edge` 2 m)와 노이즈 왜곡(`breakup` 3 m)이 들어간다. 반듯한 선이 필요하면 둘 다 0으로 준다.
  - `map_naturalize_surfaces`는 칠한 경계 전체를 왜곡한다. `protect_layers`에 넣은 레이어(도로)는 선을 유지한다.
  - 셰이더는 섞이는 픽셀에 레이어별 월드 노이즈를 더한다(`boundary_breakup`).
- **텍스처 가져오기**: `map_import_ground_layer`는 텍스처 묶음 폴더로 Terrain Layer를 만들고 카탈로그에 등록한다.
  - 마스크 채널: R=0, G=AO, B=높이, A=1−roughness
- **반사**: 구운 반사 프로브, clear coat, 반사 과장 항으로 만든다.
  - URP 17.6의 SSR은 스크립팅 정의 `URP_SCREEN_SPACE_REFLECTION`을 켜야 컴파일된다. `map_enable_reflections`와 셰이더 키워드는 준비되어 있지만 정의는 꺼 두었다.
- **바퀴자국**: `MapGroundSurface.StampSegment`가 진흙 레이어에 세션 마스크로 자국을 남긴다. 지금은 부르는 곳이 없다(플레이어 차량을 뺐다).
- **계획(미구현)**: 포탄 자국 같은 충격 흔적 마스크, 바위·건물의 URP 데칼.

## 길

- **데이터**: `MapRoad`는 Unity Splines의 `SplineContainer`와 설정(단면, 폭, 띄움, 어깨 폭, 표면 레이어)만 저장한다. 메시는 로드할 때나 스플라인·설정·Transform이 바뀔 때 다시 만든다.
- **높이**: 단면마다 좌우 지형 높이를 따라 기울인다.
  - 지형이 길을 뚫지 않을 만큼만 올리고, 길이 방향으로 평균을 낸다(기본 8 m).
  - 가장자리에는 지형 아래로 내려가는 어깨가 붙는다.
- **단면** `MapRoadProfile`

  | 단면 | 모양 |
  | --- | --- |
  | `flat` | 평탄 |
  | `crowned` | 중앙 2% 볼록 |
  | `rutted` | 바퀴자국과 가운데 둔덕 |
  | `curbed` | 0.15 m 연석 |
  | `embankment` | 둑 |

  가장 낮은 점이 기준면이라 지형 아래로 꺼지지 않는다.
- **재질**: Terrain Layer 텍스처로 URP Complex Lit 재질을 맵 폴더에 만든다. 지면 설정의 젖음·틴트를 따라간다.
- **연동**
  - 식생 생성은 길과 어깨를 건너뛴다.
  - 네비게이션은 길 표면 높이와 길 자체 경사를 쓴다.
  - MeshCollider가 붙는다.
- **교차로**: 메시를 겹쳐 둔다. 높이가 비슷하면 한쪽 `lift`를 조금 올린다.
- **명령**: `map_add_road`, `map_edit_road`(비운 값 유지), `map_remove_road`, `map_rebuild_roads`. Workspace에는 **Roads** 패널이 있다.
- **없는 것**: 다리, 길 가장자리와 지형의 블렌딩, 길 위 웅덩이.

## 프리팹 배치

- **팔레트**
  - Workspace의 **Prefab placement**에서 팔레트(`Create → Planting Day → Map Prefab Palette`)를 지정한다.
  - 검색어의 각 단어는 이름이나 태그에 포함되어야 한다.
- **배치**: **Preview footprint**로 지형·겹침을 검사하고 **Place prefab**으로 배치한다. 선택한 배치물은 이동·잠금·삭제할 수 있다.
- **배치 속성**

  | 속성 | 용도 |
  | --- | --- |
  | 분류와 분위기 태그 | 프롬프트에 맞는 후보 검색 |
  | 바닥 면적(로컬 XZ 사각형), 최대 경사, 지면 정렬, 최소 간격 | 놓을 수 있는지 판정 |
  | 이동 차단 여부, 식생 배제 여유 폭, 출입구 위치·방향 | 식생 생성, 네비게이션, 연결 검사 |

- **독립성**: 배치 인스턴스는 당시의 속성을 저장하므로 이후 팔레트를 고쳐도 영향을 받지 않는다.
- **네비게이션 외곽**: 원본 프리팹에 `MapNavFootprint`가 있으면 바닥 면적 사각형 대신 그 모양을 쓴다.

## 식생

같은 지역 규칙(`MapFoliageRegion`)으로 세 가지 결과를 만든다.

| 방식 | 저장 | 그리기 | 쓰는 경우 |
| --- | --- | --- | --- |
| 레이어 인스턴스(`output = Instanced`) | 맵 루트 `MapFoliageLayer`에 직렬화 | `MapFoliageRenderer`(GPU 인스턴싱, 모든 LOD, 인스턴스 컬링 없음) | 많고 하나씩 고칠 필요 없는 잔디·풀 |
| 프리팹 오브젝트(`output = PrefabObjects`) | `Foliage Trees` 루트(`MapFoliageTreeRoot`) 아래 Prefab Instance와 `MapFoliageTreeObject` | 일반 렌더러 | 하나씩 옮기고 고칠 나무 |
| 터레인 나무 | TerrainData의 `TreeInstance` | Unity 터레인(약 2배 빠름) | 배치가 끝난 뒤 위 둘을 구워 넣을 때 |

- **지역 규칙**
  - 값: 정규화 XZ 구역, Terrain Layer, 프리팹, 시드, 밀도, 최소 간격, 최대 경사, 스케일 범위, 군락(`clustering`, `cluster_scale`), 지역 경계 감쇠(`edge_falloff`)
  - 배치는 Poisson disc 샘플링으로 최소 간격을 지킨다. 시드는 지역 ID와 섞는다.
  - 값 검사는 `MapFoliageRegion.Problem()` 하나가 한다.
- **점유**
  - 다른 지역, 수동 인스턴스, 프리팹 오브젝트가 있는 자리는 그 지역의 간격으로 점유된다.
  - 프리팹 오브젝트 주변 `objectClearance` 원 안에는 다른 지역의 식생이 생기지 않는다.
  - 그래서 나무 지역을 먼저 만들고 잔디를 나중에 만든다.
- **제외**: 길, 건물 바닥 면적과 식생 배제 여유 폭, 제외 사각형(`map_exclude_foliage`)에는 생기지 않는다. 식생 배제와 이동 차단은 별도 속성이다.
- **수동 편집**
  - 수동 인스턴스(`map_plant_foliage`, Workspace의 Plant)는 재생성해도 남는다.
  - 프리팹 오브젝트는 옮기거나 `Pinned`를 켜면 재생성해도 남는다. 나머지는 같은 시드로 다시 만들어진다.
  - 지역당 오브젝트는 5,000개까지다.
- **프리팹 루트 스케일**: 레이어 렌더러, 프리팹 오브젝트, 터레인 나무, 네비게이션이 모두 같은 규칙을 쓴다(`MapFoliagePrefabs`).
  - 프리팹 루트의 스케일은 적용하고, 음수면 반전한다.
  - 루트의 위치·회전은 무시한다. Unity 터레인 나무와 같은 방식이다.
- **터레인 베이크**(`MapFoliageTerrainBake`, `Foliage Trees` 인스펙터)
  - 무엇을: 레이어 인스턴스, 선택하면 프리팹 오브젝트도 `TreeInstance`로 옮긴다.
  - 값 변환: 위치는 지형 기준 0~1, 높이는 높이맵, 회전은 yaw, 스케일은 `widthScale = heightScale` = 인스턴스 스케일이다.
  - 구운 나무에는 `lightmapColor.a = 253` 태그를 붙인다. 다시 구우면 태그된 나무만 바꾸고, 브러시로 심은 나무는 건드리지 않는다.
  - 굽고 나면 레이어는 그리지 않는다(`TerrainBaked`). 구운 오브젝트는 숨기고 기록한다. **Unbake**가 모두 되돌린다.
  - 굽기에서 빠지는 것: 지형 밖 인스턴스, LODGroup이나 루트 메시가 없는 프리팹. 리포트에 남는다.
    - PrefabObjects 지역은 생성할 때 이런 프리팹을 경고한다.
  - 리포트에 남는 그 밖의 경우: 0.1 m 넘게 떠 있던 인스턴스, 기울기·비균일 스케일.
  - 구운 뒤 레이어를 고치면 보이지 않으므로 경고한다. 분석 경고, `needsTerrainTreeBake`, Workspace 메시지에서 알린다.
  - **Import**는 터레인 나무를 같은 위치의 프리팹 오브젝트로 되돌린다.
- **흔들림(BotD/Lit 바람 코드)**: 바람 외에 두 가지가 식생을 기울인다. 레이어 렌더러, 프리팹 오브젝트, 터레인 나무 모두 같은 머티리얼로 반응한다.
  - 두 효과의 상태는 씬마다 `FoliageEffects` 컴포넌트가 갖는다. `FoliageEffects.For(scene)`가 씬 루트에서 찾고, 없으면 숨은 오브젝트(저장하지 않음)로 만든다. 셰이더 전역값은 활성 씬의 것만 카메라 렌더 직전에 올린다. 정적 상태는 없다.
  - 충격파 `FoliageEffects.For(scene).Shockwaves.Trigger`: 동시에 4개. 자리가 차면 가장 먼저 끝날 충격파를 밀어낸다. 종류별 반응은 Shock Amplitude / Damping / Frequency Scale.
    - `hold`(초): 식물을 첫 기울기(진동의 1/4 주기)에서 그만큼 붙잡는다. 같은 설정의 충격파가 유지 시간 안에 다시 오면 새로 만들지 않고 기존 것의 시작점을 옮기고 유지를 늘린다(연사). 유지가 끝나면 그 자리에서 이어 감쇠 진동한다. 셰이더(`GetShockwave`)와 C#(`FoliageShockwaves.PlantTime`)이 같은 식을 쓴다.
    - 붙잡힌 부분은 잎 떨림 증폭(`ShockwaveFlutterBoost`)에서 빼고, 눌린 만큼 떨림을 줄인다.
  - 밀어내기 `FoliageInteractor` 컴포넌트: 오브젝트와 지나온 경로 주변의 식생이 거리에 따라 점점 기울고, 지나간 자리는 `recovery`초에 걸쳐 선다.
    - 경로는 선분으로 보낸다(`FoliageEffects.Interaction`, 셰이더 슬롯 16개). 인터랙터는 켜질 때 자기 씬의 효과에 등록한다. 카메라마다 올릴 때 그 카메라에 가까운 선분(지금 구간이든 자국이든)부터 슬롯을 준다. 멀리 있는 무리가 화면 안 캐릭터의 슬롯을 빼앗지 않는다. 카메라 없이 `Collect()`하면 지금 구간, 그다음 최신 자국 순이다.
    - 바깥쪽 기울기는 중심선 0 → 반경 40%에서 최대 → 반경 끝 0이다. 중심선 근처는 진행 방향으로 눕는다.
    - 기울기는 세기 × Character Push에 비례하고 1에서 최대다. 충격파와 따로 계산하며 잎 떨림을 키우지 않는다.
    - 반응 크기는 머티리얼의 Character Push(`_InteractionResponse`)로 정한다. 0이면 반응하지 않는다(나무).
    - 단일 피벗(`_ANIM_SINGLE_PIVOT_COLOR`, 풀·고사리)과 절차적 가지(`_ANIM_PROCEDURAL_BRANCH`, 일부 관목) 모드만 반응한다. 계층 피벗 나무는 반응하지 않는다.
- **절차적 잔디(Terrain 디테일 메시)**: Terrain의 Paint Details 브러시로 칠하는 3D 잔디다. 배치와 그리기는 Terrain이 한다(GPU 인스턴싱). 위의 지역 규칙·BotD 바람과는 따로 동작한다.
  - 에셋(`Assets/Map Resources/Grass/Procedural Grass/`)
    - `Procedural Grass Clump.asset`: 공유 메시. 풀잎 7개(뿌리 폭 5~7.2 cm, 포기 반경 11 cm), 잎마다 6구간 곡선 리본이 끝으로 갈수록 좁아져 한 점으로 끝난다. 정점 91개, 삼각형 77개다. 알파 클립 없이 실제 지오메트리로 외곽선을 만든다.
    - `Procedural Grass.mat`: 셰이더 `Planting Day/Procedural Grass`. GPU 인스턴싱이 켜져 있다.
    - `Procedural Grass.prefab`: MeshFilter와 MeshRenderer뿐이다. 그림자를 드리우고 받는다.
    - 메뉴 **Map Tool/Procedural Grass/Build Assets**가 위 셋을 만든다. 다시 실행하면 같은 에셋을 덮어써 GUID가 유지되고, 머티리얼 값도 남는다. 메시는 `GrassClumpShape`(에디터)가 시드로 한 번 만든다. 실행 중에 메시를 만들지 않는다.
  - 메시 데이터
    - UV2 = 잎 뿌리(오브젝트 공간 xyz)와 높이(뿌리 0 → 끝 1). UV3 = 잎 길이, 난수, 강성. UV0 = 폭 방향 0~1과 높이.
    - 한 잎의 좌우 정점은 같은 뿌리와 높이를 가진다. 그래서 같은 시점·방향으로 움직인다.
    - bounds는 셰이더가 휠 수 있는 최대치(끝 각도 1.5 rad)만큼 수평으로 넓혀 두었다.
  - 등록: **Map Tool/Procedural Grass/Add To Selected Terrain**. 선택한 Terrain의 디테일 목록에 GPU 인스턴싱 디테일 메시로 넣는다. 아무것도 칠하지 않는다.
    - 디테일 해상도가 0이면 1 m에 4칸(32칸 단위)으로 빈 디테일 맵을 만든다.
    - 기본값: 폭 0.85~1.2, 높이 0.8~1.25, 밀도 6, Align To Ground 0.2. 되돌리기가 된다.
  - 변형: 모든 패스(UniversalForwardOnly, ShadowCaster, DepthOnly, DepthNormals)가 `ProceduralGrassDeform.hlsl`의 `GrassDeform` 하나를 쓴다. 색·그림자·깊이에서 잎 위치가 같다.
    - 잎은 뿌리를 축으로 곡률이 일정한 호처럼 휜다. 끝으로 갈수록 많이 휘고, 뿌리는 움직이지 않는다.
    - 시점과 방향은 뿌리의 월드 XZ로 정한다. 인스턴스의 회전·스케일은 행렬로 반영한다. 잎 길이는 인스턴스의 위쪽 축 스케일을 따른다.
  - 바람(머티리얼 값): 바람 방향(월드 XZ), 기울기, 돌풍 크기·이동 속도, 흔들림 세기·주기. 돌풍은 월드 좌표의 노이즈가 바람 방향으로 흘러가는 것이다. 그래서 여러 포기를 차례로 지나간다. 충격파에 눌린 만큼 바람은 약해진다.
  - 충격파: `FoliageEffects.For(scene).GrassWaves.Trigger(위치, GrassShockSettings, 출처?)`. 게임에서는 `World.Effects.GrassShock(위치, 설정?, 출처?)`로 부른다. 몬스터 처치, 총알 착탄, 총 발사(총구), 디버그 F 키/가운데 클릭이 자동으로 부른다(`docs/game-framework.md`의 `EffectManager`).
    - 설정 `GrassShockSettings(세기, 속도 m/s, 폭 m, 최대 반경 m, 유지 초)`. 기본 1, 8, 1.5, 12, 0이다.
    - 동시에 8개(`GrassShockwaves.MaxWaves`)까지 함께 퍼진다. 새 파동이 와도 앞 파동은 그대로 이어진다. 겹치는 곳에서는 각 파동이 자기 중심에서 바깥쪽으로 미는 힘을 더하고, 머티리얼의 Max Bend로 제한한다. 자리가 차면 가장 먼저 끝날(거의 가라앉은) 파동이 자리를 내준다.
    - 유지(`hold`): 파면이 지나간 뒤 그만큼 더 눌러 둔다. 같은 출처(참조 비교)가 같은 설정으로 유지 시간 안에 다시 부르면 새 파동을 만들지 않고, 기존 파동의 중심을 새 위치로 옮기고 유지를 늘린다. 연사하는 동안 총구 앞 잔디가 눌린 채로 있다가 멈추면 일어선다. 출처가 없으면 언제나 새 파동이다.
    - 호출할 때만 셰이더 전역값을 올린다(매 프레임 올리지 않는다): `_GrassWaveCount`, `_GrassWaveCenters[8]` = 중심 xyz, 시작 시간, `_GrassWaveParams[8]` = 세기, 속도, 폭, 반경, `_GrassWaveHolds[8]`.x = 유지 초. 가라앉은 파동은 셰이더에서도 0이므로 다음 호출 때 정리한다.
    - 셰이더 비용: 각 정점이 사용 중인 파동 수만큼 반복한다. 반경 밖이거나 이미 가라앉은 파동은 거리 비교만 하고 건너뛴다.
    - 셰이더는 `_Time.y`로 경과 시간을 계산한다. 시작 시간도 같은 시계(`FoliageClock`: Play에서는 `Time.time`, 에디터에서는 실제 시간)로 잰다. 둘 다 URP가 `_Time`에 쓰는 값과 같다.
    - 각 잎은 거리/속도 초 뒤에 반응을 시작한다. 그 전에는 바람만 받는다.
    - 도착하면 0.03~0.12초 만에 눕는다. 파면이 지나가는 동안(폭/속도 초) 누운 채로 있다. 그 뒤 감쇠 스프링으로 돌아오며 첫 반동이 `_ShockRebound`(기본 기울기의 20%)까지 간다.
    - 최대 반경의 `_ShockFadeStart`(기본 60%)부터 반경까지 부드럽게 0이 된다. 중심 0.35 m 안은 방향이 없으므로 기울기를 0으로 줄인다(NaN 없음).
    - Play가 시작될 때(`RuntimeInitializeOnLoadMethod`)와 에디터로 돌아올 때 전역값을 0으로 지운다. 이전 실행의 충격이 다시 터지지 않는다.
    - C# `GrassShockwaves.Push/Bend/Lean`이 셰이더와 같은 식으로 결과를 예측한다(테스트용).
  - 위에서 볼 때 눕히기(머티리얼 값): 카메라가 내려다볼수록 잎을 포기 바깥쪽(포기 중심 → 뿌리 방향)으로 더 눕힌다. 서 있는 잎은 위에서 보면 길이가 거의 안 보이고 포기 사이로 흙이 보이기 때문이다.
    - `_TopViewLean`(Lean Seen From Above, 기본 0.9 rad)을 카메라 피치 `_TopViewFrom`(기본 35°)부터 `_TopViewFull`(기본 75°)까지 부드럽게 더한다. 35° 아래(게임 기본 시점 24° 포함)에서는 그대로다. 바람·충격파·밀기와 더한 뒤 Max Bend로 제한한다.
    - 피치는 `FoliageEffects`가 카메라마다 렌더링 직전에 올리는 전역값 `_GrassViewDown`(피치의 sin, `GrassView`)이다. 카메라 하나에 값 하나라서 색·깊이·그림자 패스가 같은 잎을 본다. 씬 뷰 카메라도 자기 피치를 쓴다.
    - 씬에 `FoliageEffects`가 아직 없으면(편집 모드에서 아무도 `FoliageEffects.For`를 부르지 않았을 때) 값이 0이라 눕지 않는다.
  - 캐릭터 밀기: 셰이더가 `FoliageInteraction`이 카메라마다 올리는 구간 전역값(`_FoliagePushA/B/Params/Count`, `FoliageInteractor`마다 지금 구간 하나와 사라져 가는 자국)을 BotD 식생과 똑같이 읽는다. 경로에서 바깥으로 눕고, 경로 한가운데는 걸어간 방향으로 눕는다(`GetFoliagePush`와 같은 식). 자국의 회복은 interactor의 Recovery 값을 따른다. 기울기는 머티리얼 `_PushBend`(Character Push Lean, 기본 0.9 rad)다. 밀리는 동안 바람은 약해진다.
    - 플레이어는 `PlayerBody`가 붙이는 interactor로, Robot Sphere Enemy는 프리팹에 붙인 interactor로 민다. 잔디를 밀게 할 오브젝트에는 `FoliageInteractor`를 붙인다.
  - 테스트 수단
    - `GrassShockTester` 컴포넌트: 인스펙터의 Trigger 버튼(에디터·Play 모두), Play 시작 시, 또는 몇 초마다 자기 위치에서 충격파를 낸다. 입력 설정은 필요 없다. 반복 간격보다 유지 시간을 길게 하면 연사처럼 파동이 이어진다.
    - 메뉴 **Map Tool/Procedural Grass/Shock Wave At Scene View Center**.
    - 시험 씬 `Test/Procedural Grass Test.unity`: 자체 TerrainData에 잔디가 칠해져 있다. 테스터가 3초마다 충격을 내고, 4 m·8 m 거리 표시 기둥이 있다.
  - 비용: 포기 하나가 77삼각형이고, 그림자 맵과 DepthNormals에서 한 번씩 더 그린다. 넓게 칠할 때는 디테일 밀도, Terrain의 Detail Density·Detail Distance, 프리팹의 그림자 드리우기가 주 조절점이다. 측정값은 changelog에 있다.
  - 실행 중 품질 조절: `GrassQuality(밀도 비율, 거리 m, 그림자)`를 `GrassQualityControl`이 지형에 적용한다. 게임에서는 `World.Graphics.SetGrass(GrassQuality.Low)`로 부른다. 옵션 메뉴 UI는 아직 없다.
    - 밀도: 지형의 Detail Density = 저작값 × 비율. 그 지형의 모든 디테일 레이어에 적용된다.
    - 거리: Detail Distance = min(저작값, 옵션 거리). 맵에서 정한 거리보다 멀어지지 않는다.
    - 그림자: 지형 디테일 레이어가 쓰는 절차적 잔디 머티리얼의 `ShadowCaster` 패스를 끄고 켠다(`SetShaderPassEnabled`). 저작 때 꺼져 있던 머티리얼은 계속 꺼져 있다.
    - 항상 처음 기록한 저작값에서 계산하므로 여러 번 적용해도 누적되지 않는다. `Restore`가 모두 되돌린다. 머티리얼은 공유 에셋이라 에디터에서는 꼭 되돌려야 한다(게임 월드가 종료 때 한다).
    - 프리셋과 비용(1080p 쿼터뷰, 시험 지형 전체, RTX 5070 Ti): Low 0.5·50 m·그림자 끔 약 0.65 ms, Medium 0.75·65 m·그림자 끔 약 1.1 ms, High 1·80 m·그림자 켬 약 4.0 ms. 참고로 밀도 0.5에 그림자를 켜면 약 1.0 ms, 0.75에 켜면 약 2.4 ms다.
  - Hillside House Mudflat 지형에는 디테일 0번으로 등록만 되어 있고 칠해져 있지 않다.
- **Workspace Foliage 패널**: 지역 선택, Output, 후보 수, 생성, 시점 중심에 심기·제외, 터레인 굽기·해제, 트리 루트 선택.
- **명령**: `map_add_foliage_region`(`output`, `object_clearance`, `scale_min/max` 등), `map_bake_foliage`, `map_plant_foliage`, `map_exclude_foliage`, `map_bake_terrain_trees`, `map_unbake_terrain_trees`, `map_import_terrain_trees`.

## 네비게이션

### 구조

맵 위 물체는 길찾기와 따로 **맵 오브젝트 색인**(`MapObjectIndex`, 아래 참고)에 있다. 그리드(`MapNavigationGrid`)는 지형 층을 굽고, 색인을 읽어 프로필 뷰를 만든다. 길찾기는 그리드 A*로 한다(NavMesh 전환은 검토 후 하지 않기로 했다).

그리드 에셋은 구운 데이터와 뷰 캐시만 갖고, 일은 그 데이터 위에 만든 부품이 한다(`Runtime/Navigation/`). 공개 API는 그리드에 그대로 있다.

| 부품 | 맡는 일 |
| --- | --- |
| `MapNavTerrain` | 지형 층 읽기: 칸 좌표, 표면, 은신, 구멍, 이웃 칸으로 갈 수 있는지(단차·경사·길) |
| `MapNavViewBuilder` | 프로필 뷰 만들기(경계, 구멍, 표면, 물체 외곽, 움직이는 물체, 걸음 마스크)와 물체가 바뀐 구역 다시 찍기 |
| `MapNavAreaLabeler` | 연결 구역: 구운 라벨 쓰기 또는 채우기, 굽기용 압축 |
| `MapNavRouter` | A* 경로, 직선 통과, 가장 가까운 열린 칸, 경로 다듬기 |
| `MapNavProfile`, `MapNavView`, `MapNavBakeData` | 프로필, 프로필별 뷰, 굽기 입력 |

1. **지형 층**(굽기): 칸마다 높이, 경사, 경계 경사(동·북), 표면, 은신 밀도, 구멍.
   - 표면 우선순위: 길 > `MapNavArea` 메시(물 등) > 가장 강한 스플랫 레이어(`surfaceRules`, 없으면 레이어 이름으로 추정)
   - 은신 밀도는 콜라이더 없는 풀·고사리의 수다.
2. **오브젝트 참조**: 그리드는 색인 에셋을 직렬화해 참조하고, 색인의 `Changed`·`RuntimeReset`을 구독한다.
3. **프로필 뷰**(런타임, 설정 해시로 캐시): 진입 불가 표면, 구멍, 그리고 색인에서 프로필이 막는 활성 부품과 움직이는 물체를 막힘 거리만큼 찍고, 칸 비용(표면 비용 + 은신 비용)을 계산한다.
   - 지형에서 온 막힘(`terrainReasons`)을 따로 갖는다. 색인이 바뀌면 그 영역만 `terrainReasons`에서 다시 시작해 물체를 다시 찍는다(아래 "뷰 갱신").
   - 4방향 이동은 단차·경사 한계로 판정한다.
   - 대각선은 양쪽 L자 경로가 모두 열려 있을 때만 허용한다.

### 프로필

`MapNavigation.profiles`(`MapNavProfile`)가 이동체마다 규칙을 정한다. 하나의 굽기 결과를 모든 프로필이 같이 쓴다.

| 값 | Character(기본) | Vehicle(기본) |
| --- | --- | --- |
| 반경 | 0.3 m | 1.6 m |
| 최대 경사 / 단차 | 40° / 0.35 m | 25° / 0.25 m |
| 막는 종류 | Tree, Rock, Building, Prop, Manual | 전부 |
| 표면 비용 | 길 0.8, 진흙 1.6, 얕은 물 3, 깊은 물 진입 불가 | 길 0.6, 진흙 2.5, 물 진입 불가 |
| 막힘 여유(`clearanceMargin`) | 0.1 m | 0.1 m |

- **막힘 거리**: 막힘 거리 = 반경 + `clearanceMargin`이다.
  - 여유가 √(r² + (칸/2)²) − r(0.5 m 칸에서 Character 0.09 m) 이상이면, 이웃 칸으로 곧게 갈 때 장애물에 닿지 않는다.
  - 여유가 이보다 작으면 굽기와 `map_configure_navigation`이 경고한다.
- **설정**
  - 인스펙터나 `map_configure_navigation`(준 인자만 바꿈)으로 편집한다.
  - 프로필 이름은 대소문자를 구분하지 않는다. `GetProfile`은 모르는 이름에 예외를 던지고, `FindProfile`은 null을 돌려준다.

### 점유자와 외곽

수집하는 출처:
- 프리팹 배치
- `Foliage Trees` 아래 프리팹 오브젝트
- 터레인 나무
- 레이어 인스턴스. 레이어를 터레인으로 구웠으면 건너뛴다(중복 방지).
- 수동 차단(`manualBlocksXZ`, `map_add_navigation_mask`)

외곽을 정하는 순서:
1. 프리팹 루트의 `MapNavFootprint`
   - Shapes: 원·회전 상자 최대 8개. 루트 로컬 단위이고, 부품마다 꼭대기 높이가 있다.
   - Passable: 외곽 없이 레코드만 남긴다.
   - GroundCover: 은신으로만 센다(레코드도 없다).
   - `kind`가 None이면 종류를 추정한다.
   - 인스펙터: Fit from mesh, Add box/circle, Scene 핸들(크기·높이·위치·회전), 미터 단위 면적 비교.
   - CLI: `map_set_nav_footprint`(프리팹 에셋을 열어 저장한다).
2. 세로 캡슐·구 콜라이더가 하나뿐이면 줄기 원으로 본다. 콜라이더 없는 Tree는 수관 폭에서 줄기를 추정한다.
3. 자동 맞춤(`MapNavFootprintFit`)
   - 트리거가 아닌 콜라이더(없으면 가장 거친 LOD 메시)를 쓴다.
   - 삼각형을 높이 구간 [기록 기준 + 가라앉은 깊이, 2.5 m]으로 자른다. 인스턴스 스케일로 나눈 로컬 값이다.
   - 볼록 껍질을 만들고, 최소 면적 회전 상자와 최소 포함 원 중 작은 쪽을 쓴다.
   - (프리팹, 스케일 5% 단위, 가라앉음 5 cm 단위)로 캐시한다.
4. 배치는 위에서 모양을 얻지 못하면 배치 설정의 바닥 면적 사각형을 쓴다. 높이는 100으로 둬서 항상 막는다.

종류는 Footprint의 `kind` → 카탈로그 분류(Prop은 이름·태그로 Rock 구분) → 이름 순서로 정한다. 배치는 출입구가 있으면 Building이다.

### 기록 규칙

- **기준 높이**: 종류마다 "그 종류에 막히는 프로필들의 최소 단차"를 기준으로 둔다(`RecordThresholds`). 지면 위 높이가 기준 이하인 물체는 외곽 없이 레코드만 남긴다(데이터로는 찾을 수 있고 길은 막지 않는다). 박힌 바위, 낮은 가지 같은 것이다.
  - 지면 위 높이 = 피벗 + 꼭대기 × y 스케일 − 지형 높이
  - 터레인 나무는 지형 위에 선 것으로 본다.
- **예외**: 배치와 수동 차단은 항상 기록한다. 배치의 Blocks Movement가 꺼져 있으면 기록은 하되 막지 않는다.
- **다시 굽기 판정**: 기준은 그리드에 `recordedStep`으로 저장한다.
  - 굽고 나서 단차를 낮췄거나 막는 종류를 늘린 프로필은 `Represents(profile)`가 거짓이다. 빠진 물체가 있으니 다시 구워야 한다.
  - 오버레이 상태, `map_find_route`·`map_check_connections`의 `warning`, `map_configure_navigation`의 `needsNavigationBake`가 이를 알린다.

### 질의 API

모든 질의는 프로필을 받는다. `null`이면 굽기 때의 첫 프로필을 쓴다.

- **경로·이동**
  - `TryFindPath`: A*(8방향, 비용 가중, 질의마다 배열을 새로 만들지 않음). 출발·도착이 다른 연결 구역이면 탐색 없이 거짓을 돌려준다.
  - `CanTraverse`, `Smooth`: 직선 이동 판정과 경로 다듬기
  - `TryFindOpenCell(…, reachableFrom)`: 가장 가까운 열린 칸. `reachableFrom`을 주면 그 점과 같은 연결 구역의 칸만 고른다.
  - `BlockAt`, `IsWalkable`, `GetView`, `GetLabelledView`(연결 구역까지 붙은 뷰), `HasView`
- **연결 구역**: `AreaAt`, `AreConnected`, `AreaSize`, `AreasFromBake`. 아래 "연결 구역" 참고.
- **지형**: `SurfaceAt`, `SlopeAt`, `CoverAt`(m²당), `SampleHeight`, `TryGetCell`, `ClampCell`, `Origin`
- **칸의 물체**: `GetPartsInCell`, `GetPartsAt`은 칸에 선 활성 부품 번호를 준다(`Objects.GetPart`로 읽는다). 그 밖의 물체 질의는 `Objects`(색인)에 한다.
- **경로 확인**: `MapNavigationAuthoring.CheckRoute`와 `CheckConnections`(입구 → 광장, 각 배치 출입구)는 CLI, 캡처, Workspace가 같이 쓴다.
- **예전 그리드**: 이전 버전 Map Tool이 구운 그리드(`NeedsRebake`)는 질의에 예외를 던진다. 플레이 테스터는 Play 전에 다시 굽는다.

### 연결 구역

프로필마다 서로 오갈 수 있는 열린 칸끼리 같은 번호(1부터, 닫힌 칸은 0)를 붙인다. 닿을 수 없는 목적지를 A* 없이 바로 걸러 내는 데 쓴다.

- **움직이는 물체는 무시한다.** 움직이는 물체는 길을 막기만 하므로, 번호가 다르면 실제로도 갈 수 없다. 번호가 같으면 대개 갈 수 있지만, 움직이는 물체가 유일한 길목을 막고 있으면 A*가 실패할 수 있다.
- **계산**: 열린 칸을 4방향으로 채워 나간다. 단차·경사 규칙은 이동 마스크와 같다. 대각선 이동은 양쪽 L자 경로가 열려 있어야 하므로 4방향 구역과 같다. Hillside에서 약 5 ms다.
- **굽기**: `map_bake_navigation`이 굽기 때 프로필마다 번호(칸당 2바이트)를 그리드 에셋에 저장한다(`BakeAreas`). 저장 전에 색인의 런타임 상태를 지운다.
- **쓰는 번호**
  - 프로필 설정 해시가 굽기 때와 같고 물체 상태가 굽기 그대로면 저장된 번호를 쓴다.
  - 아니면(설정이 다른 프로필, 벌목·문 열림 등 상태 변화) 런타임에 다시 채운다.
  - 물체 상태가 바뀌면 만들어 둔 뷰의 번호를 버리고, 다음 질의 때 다시 채운다. 움직이는 물체는 번호를 건드리지 않는다. `ResetRuntimeState`가 뷰를 지우면 저장된 번호로 돌아간다.
  - 번호가 65,534개를 넘는 프로필은 저장하지 않고 런타임에 채운다.
- **쓰는 곳**: `TryFindPath`의 조기 거절, 플레이 테스터의 목적지 고르기, `map_capture mode=navigation`의 입구 도달 영역, `map_navigation_query`(`area`, `areaSize`), `map_bake_navigation`(`areas`, `largestAreaPercent`, `areasBaked`), 칸 설명("area #n").
- **효과**(Hillside, Vehicle 33구역): 닿지 않는 목적지 질의가 15.3 ms에서 0.001 ms가 되었다.

### 프로필 미리 준비

뷰는 처음 질의할 때 프로필마다 30~40 ms 걸려 만든다. 굽지 않고, 필요한 프로필만 씬을 불러올 때 만든다.

- `MapNavigation.preloadProfiles`(인스펙터): 이 맵에서 항상 쓰는 프로필.
- `MapNavigation.Awake`(Play 중, 그리드가 있을 때)가 이 목록으로 `Prepare(names)`를 불러 뷰와 연결 구역을 만든다. 모르는 이름은 경고 후 건너뛴다.
- 그 밖의 프로필은 쓰는 쪽이 직접 `Prepare(names)`를 부른다(예: 플레이어). 씬 밖에서 이름을 미리 넘기던 정적 `PreloadProfiles`는 없앴다.
- 플레이어(`Player`)는 Awake에서 Character 프로필을 준비한다. 첫 클릭에서 멈칫하지 않는다.

### 맵 오브젝트 색인

`MapObjectIndex`(에셋 `<씬 이름> Objects.asset`)는 상호작용할 수 있는 맵 물체를 길찾기 방식과 상관없이 데이터로 갖는다. GameObject가 없는 터레인 나무와 레이어 인스턴스도 들어간다. `map_bake_navigation`이 그리드와 함께 굽는다.

- **레코드**(`MapObjectRecord`, id = 표 순번)
  - 출처, 출처 키(배치 ID, `tree:<i>`, `layer:<i>` 등. 다시 구워도 같은 물체를 가리킨다), 종류, 카탈로그 ID, 이름
  - 피벗 위치와 yaw, 출입구(배치에 있으면 위치·앞 방향)
  - 외곽 부품(`MapNavOccupant`)의 범위. 막는 프로필이 없는 물체는 부품이 0개다.
- **공간 색인**: 4 m 버킷(CSR). 그리드 칸 크기와 상관없다.
- **움직이는 물체**: `MapActorRegistry`(`Runtime/Navigation/`)가 id, 마지막 외곽, 무시 범위를 갖는다. 색인의 `UpdatePosition`·`RemoveActor`·`IgnoreActor`·`GetActorsInRadius` 등은 여기로 넘긴다.
- **씬 연결**: 맵 루트의 `MapObjectRoot`가 색인을 참조하고 id별 씬 오브젝트를 갖는다(에셋은 씬 오브젝트를 참조할 수 없다).
  - `Resolve(id, out sourceIndex)`: 배치·나무 오브젝트 → GameObject, 터레인 나무 → Terrain과 나무 인덱스, 레이어 인스턴스 → 레이어와 인스턴스 인덱스, 움직이는 물체 → 그 컴포넌트
  - OnEnable·OnDisable에서 런타임 상태를 지운다. 도메인 리로드를 꺼도 Play 사이에 상태가 남지 않는다.
- **질의**
  - `Get(id)`, `FindBySourceKey`, `GetParts(id)`, `Bounds`, `Distance`
  - `QueryRadius`(가까운 순, 물체당 한 번), `QueryRect`, `QueryPoint`(외곽 안), `TryFindNearest(kinds)`. 비활성 물체는 `includeInactive`일 때만 나온다.
- **런타임 상태**(저장하지 않음)
  - `SetActive(id, false)`: 사라짐(벌목, 파괴). 칸이 다시 열린다.
  - `SetBlocks(id, bool?)`: 막힘 덮어쓰기(열린 문 등). null이면 굽기 값을 쓴다.
  - `ResetRuntimeState()`: 상태와 움직이는 물체를 모두 지운다.
  - `Version`: 상태나 움직이는 물체가 바뀔 때마다 올라간다. 경로를 다시 짤지 판단하는 데 쓴다.
- **움직이는 물체**(`INaviActor`): 종류(`NavKind`), 모양(원·회전 상자), 반폭, 지면 위 높이, 위치, yaw를 알려 주는 인터페이스.
  - id는 구운 레코드 수 이상이다. `Get(id)`, 질의, `Resolve`에 함께 나온다.
  - 막힘 규칙은 구운 물체와 같다. 프로필의 막는 종류에 들어 있고 최대 단차보다 높으면 막힘 거리 안의 칸을 닫는다(`NavigationBlock.Actor`).
  - `UpdatePosition(actor)`: 처음 부르면 등록하고, 이후에는 외곽이 바뀌었을 때만 갱신한다. `MapNavigation`에도 같은 이름이 있다.
  - `MapObjectIndex.UpdatePosition(actor, blocksMovement: false)`로 통행 가능한 위치 표식을 등록한다. 표식은 질의와 Blocking 모드의 호박색 칸에 표시된다. 이동하면 `ActorVersion`이 바뀐다.
  - `RemoveActor(actor)`: 빼고 칸을 다시 연다. 파괴된 Unity 오브젝트는 다음 질의(`GetView`)나 갱신 때 자동으로 빠진다(`PruneDestroyedActors`).
  - `IgnoreActor(actor)`: `using` 범위 동안 자기 외곽을 들어내, 자기 질의가 자기에게 막히지 않게 한다. 중첩된다.
  - `GetActorsInRadius`, `TryGetActorOccupant`, `ActorCount`
- **`MapNavActor`**: 바로 쓰는 컴포넌트(Map Tool/Navigation Actor).
  - 종류, 모양, 크기, 높이를 정한다. 크기는 오브젝트 스케일을 따른다.
  - Play 중에만 동작한다. OnEnable에서 등록하고, ¼칸 이상 움직이거나 5° 이상 돌면 갱신하고, OnDisable(파괴·씬 언로드 포함)에서 뺀다.
  - 색인이 런타임 상태를 지우면(`RuntimeReset`) 다음 LateUpdate에 다시 등록한다. 씬을 열 때 `MapObjectRoot.OnEnable`이 액터보다 늦게 돌면 등록이 지워지기 때문이다. 이 처리가 없을 때는 Hillside의 포탑과 엄폐 벽이 그리드를 막지 않았다.
- **CLI**: `map_object_query`(점·반경·종류, 출처 키, id) → 레코드, 상태, 씬 연결, 막는 프로필

### 뷰 갱신

색인의 `Changed`(바뀐 id와 영역)를 받으면, 만들어 둔 각 뷰에서 그 영역만 다시 계산한다. 움직임, 벌목, 문 열림이 모두 같은 경로를 탄다.

- 바뀐 영역 = 예전·새 외곽 + 막힘 거리 + 1칸
- 그 칸들을 `terrainReasons`로 되돌리고, 영역에 닿는 활성 부품과 움직이는 물체를 다시 찍는다.
- 이동 마스크는 1칸 더(대각선은 2칸) 넓게 다시 계산한다. 전체 뷰를 만들 때와 같은 `ComputeSteps`를 쓴다. 갱신된 뷰는 처음부터 만든 뷰와 같다(테스트로 확인).
- Hillside(256² 칸)에서 갱신 한 번은 뷰 2개 기준 약 0.2 ms다. 뷰 전체 생성은 약 30~45 ms다.
- **표시**: 움직이는 물체는 디버그 오버레이와 HUD에서 호박색(외곽 주변은 옅게)이다. 칸 설명에 "Moving actors"가 나온다.
- **플레이 테스터**
  - 몸체는 물체가 아니다.
  - 색인 `Version`이 바뀌었는데 남은 경로를 지나갈 수 없으면, 같은 목적지로 경로를 다시 짠다.
  - G 오버레이도 다시 그린다. HUD의 가장 가까운 물체는 색인에서 찾는다.

### 디버그 표시

`MapNavDebug`가 색, 범례, 칸 설명, 오버레이 메시를 한곳에서 정한다.
- Scene 뷰마다 `MapNavDebugOverlay`가 하나씩 있고, 그 뷰를 그리는 `MapNavDebugDrawer`(메시, 머티리얼, 마우스 아래 칸)를 갖는다. 설정은 `MapNavDebugSettings`가 EditorPrefs에 바로 읽고 쓴다(메모리 상태 없음).
- 사용하는 곳: Scene 뷰 오버레이, `map_capture mode=navigation`, 플레이 테스터의 G 오버레이와 HUD
- 쓰지 않는 곳: Workspace 창. 범례는 Scene 뷰 패널에 있다는 안내만 있다.

| 모드 | 색 |
| --- | --- |
| Blocking | 막는 점유자의 종류 색(Tree 초록, Rock 회색, Bush 올리브, Building 빨강, Prop 갈색. 여유 링은 옅게), 구멍 파랑, 진입 불가 표면 청록, 수동 차단 자홍, 맵 가장자리 어두운 회색, 경사·단차로 이웃에 못 가는 칸 주황 |
| Surface | 표면 종류 |
| Cost | 비용 히트맵 |
| Cover | 은신 밀도 |
| Slope | 경사 ÷ 프로필 최대 경사 |

- **Scene 뷰 오버레이**(**Map Tool → Navigation Grid Overlay**, Workspace 토글, Scene 뷰의 "Navigation Grid" 패널)
  - 고르는 것: 프로필, 모드, 반경(0이면 맵 전체), 불투명도, 점유자 외곽선, 마우스 칸 정보
  - 설정은 EditorPrefs에 저장한다.
  - 메시는 그리드·뷰·모드·범위가 바뀔 때만 다시 만든다.
- **`map_capture mode=navigation`**: 열린 칸을 입구와 같은 연결 구역인지로 나눠 칠하고(초록 도달, 보라 미도달), 입구 → 목적지 경로를 그린다. 지표를 함께 돌려준다.

### 플레이 테스터

- **구성**: 플레이어(`PWTA.Game.Player`, `Assets/Characters/Prefab/PlayerCharacter.prefab`)가 Play 모드에서 캐릭터로 맵을 돌아다닌다. 네비게이션 프로필은 Character(없으면 첫 프로필)다.
  - 플레이어는 씬에 놓지 않는다. Play가 시작되면 맵의 `Player Spawn Point`(`PWTA.Game.PlayerSpawnPoint`)에 들어온다.
  - 사격, 몬스터, 포탑, 아이템, 캐릭터 모델과 애니메이션, HUD는 게임 프레임워크의 일이다. [game-framework.md](game-framework.md)를 본다.
  - 이 절은 맵과 닿는 부분(그리드 이동, 경로, 키, 표시, 넣는 법)만 다룬다.
- **이동**
  - 구운 그리드만 따른다. 높이는 그리드 높이를 보간한다.
  - 캐릭터: 마우스 커서 쪽을 바라보고, WASD는 카메라 기준으로 움직인다(W 화면 안쪽). 바라보는 방향과 반대로 걸으면 0.75배 속도다. Shift 달리기.
  - 마우스: 왼쪽 클릭 사격, Ctrl+왼쪽 클릭 A* 이동, 오른쪽 드래그 카메라, 휠 줌.
  - 막힌 칸이나 몸체가 닿을 수 없는 구역을 누르면, 4 m 안에서 몸체와 같은 연결 구역의 가장 가까운 칸으로 간다. 없으면 이유를 표시하고 거절한다.
- **키**: Space 구르기, R 장전, Backspace 리셋(시작 위치), G 격자(Shift+G 모드), Esc 경로 취소(인벤토리 창이 열려 있으면 창 닫기), `~` HUD, 가운데 클릭이나 F 식생 충격파.
- **엄폐**(자동, 키 없음): 낮은 벽(`Cover Wall`) 1 m 안에 들어가면 쪼그려 앉는다.
  - 이동 방향과 벽면 법선의 내적이 0.5 이상(벽에서 30° 이상 멀어짐)이면 일어나서 떠난다. 그보다 작으면 웅크린 채 벽을 따라 약 2 m/s로 걷는다.
  - 엄폐 중 사격하면 일어서서 0.2초 뒤에 쏘고, 사격을 멈추고 0.6초가 지나면 다시 앉는다.
  - 자세한 동작은 [game-framework.md의 엄폐](game-framework.md#엄폐)를 본다.
- **표시**(`PlayerDebugTools`, `GameHud`)
  - 경로선과 목적지 고리(거절된 곳은 빨강), G 오버레이(몸체 주변 반경 10 m, `MapNavDebug` 색)
  - HUD의 칸 설명과 가장 가까운 점유자
- **추가**: `map_add_play_tester` 또는 Workspace에서 넣는다.
  - 맵 아래에 `Player Spawn Point`를 놓는다. 이미 있으면 옮긴다. 데려올 프리팹은 PlayerCharacter다.
  - 씬에 놓인 플레이어(예전 방식)는 지운다. 남아 있으면 스폰 포인트가 플레이어를 만들지 않기 때문이다. 명령 결과의 `removedPlacedPlayers`가 지운 수다.
  - 씬에 Game World가 없으면 Game World 프리팹 인스턴스도 놓는다.
  - 다른 위치로 옮기려면 `map_add_play_tester x=… z=…`를 쓰거나 Scene 뷰에서 포인트를 움직인다. 파란 기즈모가 몸 크기와 바라볼 방향을 보여 준다.
  - Play를 누를 때 그리드가 없거나 오래됐으면 먼저 굽는다. 스폰 포인트나 놓인 플레이어가 있는 맵이 대상이다.

## AI와 MCP 명령

Unity 에디터와 MCP가 같은 저작 코드를 호출한다. AI는 프롬프트를 영역, 에셋 조건, 배치 명령, 검증 조건으로 바꾸고, 툴은 실제 계산과 검사를 한다.

### 연결과 호출

- **연결**: 프로젝트의 Unity Pipeline이 에디터 전용 `map_` 명령을 등록한다. MCP 클라이언트에는 `unity mcp --project-path <프로젝트 경로>`를 연결한다. 터미널에서는 `unity command map_inspect`처럼 실행한다.
- **열기**: `map_create`와 `map_open`은 주변 씬을 닫지 않고 맵을 활성 씬으로 연다. 이후 명령은 활성 맵을 대상으로 한다. 생성은 기존 이름을 덮어쓰지 않는다.
- **저장**: `map_save`로 명시적으로 한다.
- **좌표**
  - 높이 생성 평탄화, 표면 페인팅, 식생 지역은 0~1 정규화 XZ다.
  - 배치·경로·제외·차단 좌표는 월드 XZ 미터다.
- **다시 굽기**: 지형, 건물, 수동 차단, 식생 출처를 바꾸면 `map_bake_navigation`을 다시 호출한다.
- **결과 형식**: 명령 결과에는 생성된 ID, 변경 범위, 실패 원인이 들어간다.
  - 경로 실패: `StartBlocked`, `DestinationBlocked`, `Disconnected`
  - 다시 굽기가 필요할 때: `needsNavigationBake`, `needsTerrainTreeBake`

| 기능 | 명령 |
| --- | --- |
| 맵·조회·저장 | `map_create`, `map_open`, `map_inspect`, `map_sample_terrain`, `map_save` |
| 지형·표면 | `map_generate_heights`, `map_import_raw16`, `map_paint_surface`, `map_naturalize_surfaces`, `map_set_ground`, `map_import_ground_layer`, `map_enable_reflections` |
| 분위기·확인 | `map_set_atmosphere`, `map_capture` |
| 배치 | `map_set_palette`, `map_search_prefabs`, `map_preview_placement`, `map_place_prefab`, `map_move_prefab`, `map_lock_prefab`, `map_remove_prefab` |
| 길 | `map_add_road`, `map_edit_road`, `map_remove_road`, `map_rebuild_roads` |
| 식생 | `map_add_foliage_region`, `map_bake_foliage`, `map_plant_foliage`, `map_exclude_foliage`, `map_bake_terrain_trees`, `map_unbake_terrain_trees`, `map_import_terrain_trees` |
| 네비게이션 | `map_configure_navigation`, `map_set_navigation_surface`, `map_set_nav_footprint`, `map_add_navigation_mask`, `map_set_route_landmarks`, `map_bake_navigation`, `map_navigation_query`, `map_object_query`, `map_find_route`, `map_check_connections`, `map_add_play_tester` |
| 리소스·테마 | `map_search_resources`, `map_scan_resources`, `map_register_resource`, `map_inspect_resource`, `map_edit_resource`, `map_resource_themes`, `map_edit_resource_theme`, `map_preview_resource_theme`, `map_apply_resource_theme` |

### 분위기와 캡처

- **분위기**: 새 맵은 `clear_day` 분위기로 시작한다. 구성은 태양, 절차적 하늘, Trilight 주변광, 안개, 반사 프로브, 전역 Volume이고, 에셋은 맵 폴더에 저장한다.
  - 프리셋: `clear_day`, `overcast`, `golden_hour`, `wet_overcast`, `misty`, `rainy_dusk`
  - 안개 밀도는 `map_set_atmosphere`의 `fog_density`로 덮어쓴다.
  - RenderSettings 변경은 Undo 대상이 아니다.
- **`map_capture`**: PNG와 범례·지표를 돌려준다.
  - `top`, `view`: 실제 렌더링
  - `height`, `slope`, `surface`, `foliage`, `navigation`: 분석 이미지
  - 탑뷰 계열은 북쪽(+Z)이 위이고, 월드 격자, 바닥 면적, 출입구, 입구·광장 표시를 그린다.
  - `output_path`를 주면 파일로 저장한다.
  - 모드마다 클래스가 있다(`Editor/Capture/`: `TopCapture`, `ViewCapture`, `HeightCapture`, `SlopeCapture`, `SurfaceCapture`, `FoliageCapture`, `NavigationCapture`). `MapCapture`는 모드를 찾아 그리게 하고 탑뷰면 격자·배치를 덧그린다. 새 모드는 `MapCaptureMode`를 상속한 클래스를 만들고 목록에 한 줄 더하면 된다.
  - 공용 도구: `CaptureCamera`(임시 카메라 렌더), `CaptureFrame`(월드 좌표 선·점, 배치 외곽, 좌표 격자와 숫자), `CaptureShading`(음영, 높이 색, 등고선, 레이어 평균색).

### 폐광 마을 예제

> 안개 낀 폐광 마을을 만들어 줘. 완만한 언덕 아래에 낡은 목조 집 세 채와 작은 광장을 배치하고, 남쪽 입구에서 광장과 집 세 채의 문 앞까지 걸어갈 수 있게 해줘. 길에는 풀을 심지 말고 검증을 통과하면 새 씬으로 저장해 줘.

1. `map_create`로 새 맵을 연다. `map_generate_heights`에 기복 6 m, 평탄화 높이 10 m, 평탄화 사각형 `z=0, depth=0.72`를 준다.
2. `map_inspect`에서 Gravel 레이어 인덱스를 찾고 `map_paint_surface`로 입구 길과 광장을 칠한다. `map_set_atmosphere overcast fog_density=0.018`을 적용한다.
3. `map_set_palette mining_village`로 팔레트를 고르고, `map_search_prefabs "worn wooden mining"`으로 집 세 채를 찾는다. `(48, 62)`, `(64, 62)`, `(80, 62)`에 `yaw=180`으로 미리 검사한 뒤 배치한다.
4. `map_exclude_foliage x=39 z=0 width=50 depth=60`으로 마을을 비운다. Grass 레이어에 `meadow_grass` 지역을 추가하고 후보 수를 확인한 뒤 생성한다.
5. `map_set_route_landmarks`로 입구 `(64, 3.2)`와 광장 `(64, 50)`을 지정한다. `map_bake_navigation` 후 `map_check_connections`가 네 목적지를 모두 확인하면 `map_save`로 저장한다.

이 흐름은 테스트 `CreatesAndValidatesMiningVillageUsingMapCommands`가 그대로 실행한다.

## 다른 Unity 게임으로 내보내기(계획)

전체 맵은 씬을 중심으로 내보낸다. 일부만 재사용할 때는 선택한 프리팹, 지형 레이어, 머티리얼, 텍스처와 그 의존성을 내보낸다.

| 패키지 | 포함 범위 |
| --- | --- |
| 맵·리소스 | 씬, TerrainData, Terrain Layer, 원본 프리팹, 모델·머티리얼·텍스처, 식생 데이터, 구운 네비게이션. 첫 형식으로 `.unitypackage`를 검토한다. |
| 런타임 | 그리드 질의와 A*, 식생 렌더러, 지형 셰이더와 지면 효과를 UPM 패키지로 제공한다. 필요한 패키지와 버전을 명시한다. |
| 제작 툴 | 저작·검증·MCP·내보내기는 에디터 전용으로 분리한다. 가져온 씬을 실행하는 데 제작 툴이 필요 없어야 한다. |

- **내보내기 전 검사**: 참조와 런타임에 로드하는 셰이더·데이터를 검사하고, 누락과 별도 설치가 필요한 의존성을 보여 준다.
- **보존할 것**: GUID와 구성 요소 참조를 보존한다. 전역 설정은 덮어쓰지 않고 필요한 Unity·URP 버전과 렌더러 설정을 안내한다.
- **첫 검증**: 툴이 없는 별도 URP 프로젝트에서 씬을 열고, 렌더링과 Play 모드 경로 조회를 확인한다.

## 검증 시나리오

검증은 Edit 모드, Play 모드, 테스트 러너에서 한다. 독립 플레이어 빌드는 범위 밖이다.

1. 작은 맵에 Terrain을 만들고 높이와 표면을 편집한다.
2. 집을 배치하고 경사·표면 기준으로 식생을 만든다. 길과 건물 주변은 비우고, 수동으로 심은 나무를 남긴다.
3. 그리드를 굽고 입구에서 광장과 각 출입구까지 경로를 확인한다.
4. 지형과 건물을 바꾸고 다시 계산한다. 잠근 나무는 유지되고, 건물 옛 자리는 열리고, 새 자리는 우회해야 한다. Undo/Redo가 된다.
5. 저장하고 다시 열어 지형, 프리팹 연결, 식생, 그리드가 복원되는지 확인한다.
6. 같은 작업을 MCP 명령으로 한다(폐광 마을 예제).
7. 패키지로 내보내 별도 URP 프로젝트에서 실행한다(미구현).

MapTool Edit 모드 테스트(`Assets/Scripts/MapTool/Tests/Editor`)는 이 시나리오의 1~6을 다룬다. 맵을 만드는 공용 픽스처는 `MapTestMaps`다.

## 아직 정할 사항

- 팔레트의 표준 태그 목록과 태그 검토 흐름
- 큰 맵·많은 NPC용 경로 가속: 고정 목적지 거리장, 랜드마크 휴리스틱(ALT), 계층 경로(HPA*). Hillside에서 A*는 2~14 ms라 아직 필요 없다.
- 오브젝트 이동 시 청크 재굽기
- 씬에 직접 놓은 프리팹(배치·식생 출처가 아닌 것)을 네비게이션에 넣을지
- 타일 편집·런타임 스트리밍
- MCP 명령 스키마, 부분 실패 처리, 여러 명령을 한 Undo로 묶는 방법
- 리소스 매니저 후속 작업: 카드 그리드와 비교 표, 기후·태그 별칭, 텍스처 묶음에서 Terrain Layer 생성
- 충격 흔적 마스크와 데칼, 다리, 길 가장자리 블렌딩
